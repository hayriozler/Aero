using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Ui;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MudBlazor.Services;

namespace Aero.Fids.Tests;

/// <summary>The shared sign-in form hides the tenant box for one tenant, keeps tenant and username, and never a password.</summary>
public class LoginFormTests
{
    private static readonly LoginTenant _zma = new("ZMA", "ZMA Airport");
    private static readonly LoginTenant _ayt = new("AYT", "AYT Test Airport");

    private static async Task<string> RenderAsync(Dictionary<string, object?> parameters)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMudServices();
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<LoginForm>(ParameterView.FromDictionary(parameters));
            return output.ToHtmlString();
        });
    }

    [Fact]
    public async Task One_tenant_hides_the_tenant_box_and_posts_its_id()
    {
        var html = await RenderAsync(new() { [nameof(LoginForm.Tenants)] = new List<LoginTenant> { _zma } });

        Assert.DoesNotContain("id=\"login-tenant\"", html);
        Assert.Contains("<input type=\"hidden\" name=\"TenantId\" value=\"ZMA\"", html);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(0)]
    public async Task Several_or_unknown_tenants_show_the_tenant_box(int count)
    {
        var tenants = new List<LoginTenant> { _zma, _ayt }.Take(count).ToList();

        var html = await RenderAsync(new() { [nameof(LoginForm.Tenants)] = tenants });

        Assert.Contains("id=\"login-tenant\"", html);
        Assert.DoesNotContain("type=\"hidden\" name=\"TenantId\"", html);
    }

    [Fact]
    public async Task A_failed_sign_in_keeps_tenant_and_username_and_has_no_password_value()
    {
        var html = await RenderAsync(new()
        {
            [nameof(LoginForm.Tenants)] = new List<LoginTenant> { _zma, _ayt },
            [nameof(LoginForm.Tenant)] = "AYT",
            [nameof(LoginForm.Username)] = "o'neil <b>",
            [nameof(LoginForm.ErrorMessage)] = "Invalid tenant, username, or password.",
        });

        Assert.Contains("value=\"AYT\"", html);
        Assert.Contains("value=\"o&#x27;neil &lt;b&gt;\"", html);
        Assert.Contains("Invalid tenant, username, or password.", html);
        var password = html[html.IndexOf("name=\"Password\"", StringComparison.Ordinal)..];
        password = password[..password.IndexOf('>')];
        Assert.DoesNotContain("value=", password);
    }

    [Fact]
    public async Task The_antiforgery_token_and_return_url_are_posted_and_icons_are_optional()
    {
        var plain = await RenderAsync(new()
        {
            [nameof(LoginForm.AntiforgeryToken)] = "tok-123",
            [nameof(LoginForm.ReturnUrl)] = "/screens",
        });
        var withIcons = await RenderAsync(new() { [nameof(LoginForm.ShowIcons)] = true });

        Assert.Contains("name=\"__RequestVerificationToken\" value=\"tok-123\"", plain);
        Assert.Contains("name=\"ReturnUrl\" value=\"/screens\"", plain);
        Assert.Contains("action=\"/login\"", plain);
        Assert.DoesNotContain("<svg", plain);
        Assert.Contains("<svg", withIcons);
        Assert.DoesNotContain("__RequestVerificationToken", withIcons);
    }

    [Fact]
    public async Task The_field_names_match_what_the_login_endpoints_read()
    {
        var html = await RenderAsync(new() { [nameof(LoginForm.Tenants)] = new List<LoginTenant> { _zma, _ayt } });

        foreach (var name in new[] { "TenantId", "Username", "Password", "ReturnUrl" })
            Assert.Contains($"name=\"{name}\"", html);
    }
}
