extern alias web;

using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using IApiClient = web::Aero.Flight.Web.Services.IApiClient;
using LoginResult = web::Aero.Flight.Web.Services.Identity.LoginResult;
using WebLoginFormModel = web::Aero.Flight.Web.Endpoints.Auth.LoginFormModel;
using WebAuthEndpoints = web::Aero.Flight.Web.Endpoints.Auth.AuthEndpoints;

namespace Aero.Flight.Tests;

/// <summary>A stale or cookie-less login form on Flight.Web goes back to /login with a message and never throws.</summary>
public class WebLoginAntiforgeryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public class FakeApi : DispatchProxy
    {
        public int Logins;

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method?.Name != nameof(IApiClient.LoginAsync))
                throw new NotSupportedException(method?.Name);
            Logins++;
            var ok = (string?)args![2] == "good";
            var result = ok
                ? new LoginResult("jwt", DateTimeOffset.UtcNow.AddHours(1), 1, "alice", ["Admin"], "UTC", "dd/MM/yyyy", "HH:mm")
                : null;
            return Task.FromResult(result);
        }
    }

    private static async Task<(WebApplication App, HttpClient Client, FakeApi Api)> StartAsync(string? keyDir = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        if (keyDir is not null)
            builder.Services.AddDataProtection().SetApplicationName("Aero.Flight.Web")
                .PersistKeysToFileSystem(new DirectoryInfo(keyDir));
        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(o => { o.Cookie.Name = "auth"; o.Cookie.SecurePolicy = CookieSecurePolicy.None; });
        builder.Services.AddAuthorization();
        builder.Services.AddAntiforgery(o => { o.Cookie.Name = "af"; o.Cookie.SecurePolicy = CookieSecurePolicy.None; });
        var api = DispatchProxy.Create<IApiClient, FakeApi>();
        builder.Services.AddSingleton(api);

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseAntiforgery();
        WebAuthEndpoints.MapAuthEndpoints(app);
        // Stands in for the /login Razor component, which matches every method; the form POST must still pick the handler.
        app.Map("/login", () => Results.Text("page"));
        app.MapGet("/token", (HttpContext ctx, IAntiforgery af) => af.GetAndStoreTokens(ctx).RequestToken);
        await app.StartAsync(Ct);

        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        var client = new HttpClient(handler) { BaseAddress = new Uri(app.Urls.First()) };
        return (app, client, (FakeApi)(object)api);
    }

    private static string? Cookie(HttpResponseMessage r, string name) =>
        r.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.Select(v => v.Split(';')[0]).FirstOrDefault(v => v.StartsWith(name + "="))
            : null;

    private static async Task<(string Token, string Cookie)> TokenAsync(HttpClient client, string? authCookie = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/token");
        if (authCookie is not null)
            req.Headers.Add("Cookie", authCookie);
        var res = await client.SendAsync(req, Ct);
        return (await res.Content.ReadAsStringAsync(Ct), Cookie(res, "af")!);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string? token, string? cookies, string password)
    {
        var fields = new Dictionary<string, string>
        {
            ["TenantId"] = "t1",
            ["Username"] = "alice",
            ["Password"] = password,
        };
        if (token is not null)
            fields["__RequestVerificationToken"] = token;
        var req = new HttpRequestMessage(HttpMethod.Post, "/login") { Content = new FormUrlEncodedContent(fields) };
        if (cookies is not null)
            req.Headers.Add("Cookie", cookies);
        return client.SendAsync(req, Ct);
    }

    [Fact]
    public async Task A_valid_form_signs_in()
    {
        var (app, client, _) = await StartAsync();
        await using var _a = app;
        var (token, af) = await TokenAsync(client);

        var res = await PostAsync(client, token, af, "good");

        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/", res.Headers.Location!.OriginalString);
        Assert.NotNull(Cookie(res, "auth"));
    }

    [Fact]
    public async Task Data_protection_keys_are_persisted_to_the_configured_folder_and_a_restart_accepts_the_old_token()
    {
        var dir = Path.Combine(Path.GetTempPath(), "aero-dp-" + Guid.NewGuid().ToString("N"));
        try
        {
            string token, af;
            var (app, client, _) = await StartAsync(dir);
            await using (app)
                (token, af) = await TokenAsync(client);
            Assert.NotEmpty(Directory.GetFiles(dir, "key-*.xml"));

            var (app2, client2, _) = await StartAsync(dir);
            await using var _a = app2;
            var res = await PostAsync(client2, token, af, "good");

            Assert.Equal("/", res.Headers.Location!.OriginalString);
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task A_wrong_password_still_reports_invalid_credentials()
    {
        var (app, client, _) = await StartAsync();
        await using var _a = app;
        var (token, af) = await TokenAsync(client);

        var res = await PostAsync(client, token, af, "bad");

        Assert.Equal("/login?error=1&tenant=t1&username=alice", res.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task A_wrong_password_sends_back_the_encoded_username_and_never_the_password()
    {
        var (app, client, _) = await StartAsync();
        await using var _a = app;
        var (token, af) = await TokenAsync(client);
        var req = new HttpRequestMessage(HttpMethod.Post, "/login")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["TenantId"] = "ZMA",
                ["Username"] = "a&b=c d/é#",
                ["Password"] = "s3cret-Pw&x",
                ["ReturnUrl"] = "//evil.example",
                ["__RequestVerificationToken"] = token,
            }),
        };
        req.Headers.Add("Cookie", af);

        var res = await client.SendAsync(req, Ct);

        var location = res.Headers.Location!.OriginalString;
        Assert.StartsWith("/login?", location);
        Assert.Equal("/login", new Uri(new Uri("http://x"), location).AbsolutePath);
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(new Uri("http://x"), location).Query);
        Assert.Equal(["error", "tenant", "username"], query.AllKeys.Order());
        Assert.Equal("a&b=c d/é#", query["username"]);
        Assert.Equal("ZMA", query["tenant"]);
        Assert.DoesNotContain("s3cret", Uri.UnescapeDataString(location));
        Assert.DoesNotContain("evil", location);
    }

    [Fact]
    public void The_retry_url_trims_caps_and_skips_empty_values()
    {
        Assert.Equal("/login?error=1", Aero.Shared.Contracts.Tenancy.LoginRetry.Url("1", " ", null));
        var url = Aero.Shared.Contracts.Tenancy.LoginRetry.Url("1", null, new string('u', 200) + "😀");
        Assert.Equal("/login?error=1&username=" + new string('u', 64), url);
        var emoji = Aero.Shared.Contracts.Tenancy.LoginRetry.Url("1", null, new string('u', 63) + "😀");
        Assert.Equal("/login?error=1&username=" + new string('u', 63), emoji);
    }

    [Fact]
    public async Task A_missing_antiforgery_cookie_redirects_with_the_expired_message()
    {
        var (app, client, api) = await StartAsync();
        await using var _a = app;
        var (token, _) = await TokenAsync(client);

        var res = await PostAsync(client, token, null, "good");

        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/login?error=expired", res.Headers.Location!.OriginalString);
        Assert.Equal(0, api.Logins);
    }

    [Fact]
    public async Task A_form_without_a_token_redirects_with_the_expired_message()
    {
        var (app, client, api) = await StartAsync();
        await using var _a = app;
        var (_, af) = await TokenAsync(client);

        var res = await PostAsync(client, null, af, "good");

        Assert.Equal("/login?error=expired", res.Headers.Location!.OriginalString);
        Assert.Equal(0, api.Logins);
    }

    [Fact]
    public async Task A_page_minted_anonymous_then_posted_while_signed_in_signs_out_the_stale_cookie()
    {
        var (app, client, api) = await StartAsync();
        await using var _a = app;
        var (token, af) = await TokenAsync(client);
        var first = await PostAsync(client, token, af, "good");
        var authCookie = Cookie(first, "auth")!;

        var res = await PostAsync(client, token, $"{af}; {authCookie}", "good");

        Assert.Equal("/login?error=expired", res.Headers.Location!.OriginalString);
        Assert.Equal(1, api.Logins);
        Assert.Contains(res.Headers.GetValues("Set-Cookie"), v => v.StartsWith("auth=;"));
    }

    [Fact]
    public async Task A_post_that_is_not_a_form_does_not_reach_the_login_handler()
    {
        var (app, client, api) = await StartAsync();
        await using var _a = app;

        var res = await client.PostAsync("/login", new StringContent("{}", System.Text.Encoding.UTF8, "application/json"), Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(0, api.Logins);
    }

    [Fact]
    public async Task The_shared_login_form_posts_the_exact_field_names_the_handler_binds()
    {
        // Flight reads the form case-sensitively: the names the shared LoginForm renders must be the model's property names.
        var services = new ServiceCollection();
        services.AddLogging();
        MudBlazor.Services.ServiceCollectionExtensions.AddMudServices(services);
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<Aero.Shared.Ui.LoginForm>(ParameterView.Empty)).ToHtmlString());

        var posted = System.Text.RegularExpressions.Regex.Matches(html, "name=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
        foreach (var property in typeof(WebLoginFormModel).GetProperties().Select(p => p.Name))
            Assert.Contains(property, posted);
    }
}
