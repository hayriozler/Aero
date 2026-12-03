using Aero.TextMessageParser.Api.Tenancy;
using Aero.TextMessageParser.Api.Tests.Infrastructure;
using System.Net;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Tenancy;

public class TenantHeaderTests
{
    [Fact(DisplayName = "Tenancy: a message without the X-Tenant-Id header is answered with 400")]
    public async Task Missing_tenant_header_is_rejected()
    {
        using var factory = new ApiFactory(removeProcessingService: true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Remove(TenantHeaderMiddleware.TenantHeader);
        var response = await client.PostAsJsonAsync("/api/textmessages", new { message = SingleTagBsm() });
        Check.Equal(HttpStatusCode.BadRequest, response.StatusCode, "The tenant decides which database stores the message.");
    }

    [Fact(DisplayName = "Tenancy: a request for an unknown tenant is answered with 404")]
    public async Task Unknown_tenant_is_rejected()
    {
        using var factory = new ApiFactory(removeProcessingService: true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Remove(TenantHeaderMiddleware.TenantHeader);
        client.DefaultRequestHeaders.Add(TenantHeaderMiddleware.TenantHeader, "nope");
        var response = await client.GetAsync("/api/parsedmessages");
        Check.Equal(HttpStatusCode.NotFound, response.StatusCode, "Unknown tenant.");
    }

    [Fact(DisplayName = "Tenancy: paths outside the message endpoints need no tenant")]
    public async Task Other_paths_need_no_tenant()
    {
        using var factory = new ApiFactory(removeProcessingService: true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Remove(TenantHeaderMiddleware.TenantHeader);
        var response = await client.GetAsync("/no-such-path");
        Check.Equal(HttpStatusCode.NotFound, response.StatusCode, "The middleware must not answer for paths it does not guard.");
    }
}
