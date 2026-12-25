using System.Net;
using Aero.Fids.Web.Endpoints.Identities;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aero.Fids.Tests;

/// <summary>A failed FIDS sign-in goes back to /login with the typed tenant and username, never the password.</summary>
public class LoginRetryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class NoTenants : ITenantStore
    {
        public Task<TenantInfo?> FindAsync(string tenantId, CancellationToken ct = default) => Task.FromResult<TenantInfo?>(null);
        public Task<IReadOnlyList<TenantInfo>> GetActiveTenantsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TenantInfo>>([]);
        public void Invalidate() { }
    }

    [Fact]
    public async Task A_failed_login_keeps_tenant_and_username_and_drops_the_password()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddAntiforgery(o => { o.Cookie.Name = "af"; o.Cookie.SecurePolicy = CookieSecurePolicy.None; });
        builder.Services.AddSingleton<ITenantStore>(new NoTenants());
        var app = builder.Build();
        app.UseAntiforgery();
        app.MapCookieAuthEndpoints();
        app.MapGet("/token", (HttpContext ctx, IAntiforgery af) => af.GetAndStoreTokens(ctx).RequestToken);
        await app.StartAsync(Ct);
        await using var _ = app;
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = new Uri(app.Urls.First()),
        };
        var tokenResponse = await client.GetAsync("/token", Ct);
        var token = await tokenResponse.Content.ReadAsStringAsync(Ct);
        var cookie = tokenResponse.Headers.GetValues("Set-Cookie").First().Split(';')[0];

        var request = new HttpRequestMessage(HttpMethod.Post, "/login")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["tenantId"] = "AYT",
                ["username"] = "o'neil & co",
                ["password"] = "s3cret-Pw",
                ["returnUrl"] = "/screens",
                ["__RequestVerificationToken"] = token,
            }),
        };
        request.Headers.Add("Cookie", cookie);
        var response = await client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        Assert.Equal("/login?error=1&tenant=AYT&username=o%27neil%20%26%20co&returnUrl=%2Fscreens", location);
        Assert.DoesNotContain("s3cret", location);
    }
}
