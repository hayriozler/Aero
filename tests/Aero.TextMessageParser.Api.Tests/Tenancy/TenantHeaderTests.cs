using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Aero.TextMessageParser.Api.Tenancy;
using Aero.TextMessageParser.Api.Tests.Infrastructure;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Tenancy;

public class TenantHeaderTests
{
    [Fact(DisplayName = "Auth: a message without a client token is answered with 401")]
    public async Task Missing_token_is_rejected()
    {
        using var factory = new ApiFactory(removeProcessingService: true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = null;
        var response = await client.PostAsJsonAsync("/api/textmessages", new { message = SingleTagBsm() }, TestContext.Current.CancellationToken);
        Check.Equal(HttpStatusCode.Unauthorized, response.StatusCode, "Only callers with a client token may post messages.");
    }

    [Fact(DisplayName = "Auth: the client app's id and secret get a token that opens the message endpoints")]
    public async Task Client_token_opens_the_endpoints()
    {
        using var factory = new ApiFactory(removeProcessingService: true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = null;

        var tokenResponse = await client.PostAsJsonAsync("/api/textparser-auth/client-token",
            new { clientId = ApiFactory.ClientId, clientSecret = ApiFactory.ClientSecret }, TestContext.Current.CancellationToken);
        Check.Equal(HttpStatusCode.OK, tokenResponse.StatusCode, "A known client app with the right secret gets a token.");

        using var body = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var token = body.RootElement.GetProperty("data").GetProperty("token").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.PostAsJsonAsync("/api/textmessages", new { message = SingleTagBsm() }, TestContext.Current.CancellationToken);
        Check.Equal(HttpStatusCode.Accepted, response.StatusCode, "The issued token must be accepted.");
    }

    [Fact(DisplayName = "Auth: a wrong client secret gets no token")]
    public async Task Wrong_secret_is_refused()
    {
        using var factory = new ApiFactory(removeProcessingService: true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = null;
        var response = await client.PostAsJsonAsync("/api/textparser-auth/client-token",
            new { clientId = ApiFactory.ClientId, clientSecret = "wrong" }, TestContext.Current.CancellationToken);
        Check.Equal(HttpStatusCode.Unauthorized, response.StatusCode, "The secret is checked against the tenant's ClientApps row.");
    }

    [Fact(DisplayName = "Tenancy: a token request without the X-Tenant-Id header is answered with 400")]
    public async Task Token_request_without_tenant_is_rejected()
    {
        using var factory = new ApiFactory(removeProcessingService: true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = null;
        client.DefaultRequestHeaders.Remove(TenantHeaderMiddleware.TenantHeader);
        var response = await client.PostAsJsonAsync("/api/textparser-auth/client-token",
            new { clientId = ApiFactory.ClientId, clientSecret = ApiFactory.ClientSecret }, TestContext.Current.CancellationToken);
        Check.Equal(HttpStatusCode.BadRequest, response.StatusCode, "The tenant decides which client apps are valid.");
    }

    [Fact(DisplayName = "Tenancy: a token request for an unknown tenant is answered with 404")]
    public async Task Unknown_tenant_is_rejected()
    {
        using var factory = new ApiFactory(removeProcessingService: true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = null;
        client.DefaultRequestHeaders.Remove(TenantHeaderMiddleware.TenantHeader);
        client.DefaultRequestHeaders.Add(TenantHeaderMiddleware.TenantHeader, "nope");
        var response = await client.PostAsJsonAsync("/api/textparser-auth/client-token",
            new { clientId = ApiFactory.ClientId, clientSecret = ApiFactory.ClientSecret }, TestContext.Current.CancellationToken);
        Check.Equal(HttpStatusCode.NotFound, response.StatusCode, "Unknown tenant.");
    }

    [Fact(DisplayName = "Tenancy: a token is not accepted for another tenant named in the header")]
    public async Task Token_for_another_tenant_is_rejected()
    {
        using var factory = new ApiFactory(removeProcessingService: true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Remove(TenantHeaderMiddleware.TenantHeader);
        client.DefaultRequestHeaders.Add(TenantHeaderMiddleware.TenantHeader, "other");
        var response = await client.PostAsJsonAsync("/api/textmessages", new { message = SingleTagBsm() }, TestContext.Current.CancellationToken);
        Check.Equal(HttpStatusCode.Forbidden, response.StatusCode, "The tenant comes from the token; the header cannot switch it.");
    }

    [Fact(DisplayName = "Tenancy: a signed-in caller needs no X-Tenant-Id header")]
    public async Task Token_alone_is_enough()
    {
        using var factory = new ApiFactory(removeProcessingService: true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Remove(TenantHeaderMiddleware.TenantHeader);
        var response = await client.PostAsJsonAsync("/api/textmessages", new { message = SingleTagBsm() }, TestContext.Current.CancellationToken);
        Check.Equal(HttpStatusCode.Accepted, response.StatusCode, "The token carries the tenant.");
    }

    [Fact(DisplayName = "Tenancy: paths outside the message endpoints need no tenant")]
    public async Task Other_paths_need_no_tenant()
    {
        using var factory = new ApiFactory(removeProcessingService: true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Remove(TenantHeaderMiddleware.TenantHeader);
        var response = await client.GetAsync("/no-such-path", TestContext.Current.CancellationToken);
        Check.Equal(HttpStatusCode.NotFound, response.StatusCode, "The middleware must not answer for paths it does not guard.");
    }
}
