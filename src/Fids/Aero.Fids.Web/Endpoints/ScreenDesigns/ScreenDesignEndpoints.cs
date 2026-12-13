using Aero.Fids.Application;
using Aero.Fids.Application.DisplayClients;
using Aero.Fids.Application.FieldMappings;
using Aero.Fids.Application.Flights;
using Aero.Fids.Application.Languages;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Application.ScreenDesigns;
using Aero.Fids.Application.Settings;
using Aero.Fids.Domain;
using Aero.Fids.Web.Boards;
using Aero.Fids.Web.Endpoints.Boards;
using Aero.Fids.Web.ScreenDesigns;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Aero.Fids.Web.Endpoints.ScreenDesigns;

public static class ScreenDesignEndpoints
{
    // Design files are written by tenants, so every one is served sandboxed: the browser gives the page an origin of
    // its own, so its scripts can neither read nor use the admin's sign-in on this host. Scripts may run; the SDK talks
    // to the hub without cookies (CORS allows any origin).
    private const string _sandboxPolicy = "sandbox allow-scripts";

    public static IEndpointRouteBuilder MapScreenDesignEndpoints(this IEndpointRouteBuilder app)
    {
        // What a display PC opens: /screen/?tenant=..&name=..(&screen=..). It is sent on to its design, with the same query.
        // One mapping: routing ignores the trailing slash, so a second one for "/screen/" makes every request ambiguous.
        app.MapGet("/screen", OpenScreenAsync);

        app.MapGet("/api/screens/resolve", async (
            string tenant, string name, ITenantStore tenantStore, IDisplayClientRegistry displayClients,
            IScreenDesignResolver resolver, CancellationToken ct) =>
        {
            var url = await ResolveUrlAsync(tenant, name, tenantStore, displayClients, resolver, ct);
            return url is null ? Results.NotFound() : Results.Ok(new { url });
        });

        app.MapGet($"{ScreenDesignUrls.Prefix}/base/{{key}}/{{**path}}", (string key, string? path, IBaseScreenDesigns baseDesigns, HttpContext ctx) =>
        {
            var file = TryNormalize(path) is { } normalized ? baseDesigns.GetFile(key, normalized) : null;
            if (file is null)
                return Results.NotFound();

            // Base designs change with a FIDS release, so screens revalidate them.
            SandboxHeaders(ctx.Response, "no-cache");
            return Results.File(file.Content, ScreenDesignPackage.ContentTypeOf(file.Path),
                entityTag: ETag(Convert.ToHexStringLower(SHA256.HashData(file.Content))));
        });

        app.MapGet($"{ScreenDesignUrls.Prefix}/{{tenant}}/{{designId:long}}/{{versionId:long}}/{{**path}}", async (
            string tenant, long designId, long versionId, string? path, ITenantStore tenantStore, IScreenDesignResolver resolver,
            HttpContext ctx, CancellationToken ct) =>
        {
            if (TryNormalize(path) is not { } normalized || !await HasFidsAsync(tenantStore, tenant, ct))
                return Results.NotFound();

            var file = await resolver.GetFileAsync(tenant, designId, versionId, normalized, ct);
            if (file is null)
                return Results.NotFound();

            // A version never changes.
            SandboxHeaders(ctx.Response, "public, max-age=31536000, immutable");
            return Results.File(file.Content, file.ContentType, entityTag: ETag(file.Hash));
        });

        var admin = app.MapGroup("/api/screen-designs").RequireAuthorization(policy => policy.RequireRole(Domain.Identities.FidsRoles.Admin));

        // A version as a developer kit: its files, the kit's README and sample data, and copies of the SDK.
        admin.MapGet("/{designId:long}/versions/{versionId:long}/export", async (
            long designId, long versionId, IScreenDesignService service, ScreenDesignKit kit, CancellationToken ct) =>
        {
            try
            {
                var files = await service.GetVersionFilesAsync(designId, versionId, ct);
                return Results.File(kit.Zip(files), "application/zip", $"screen-design-{designId}-{versionId}.zip");
            }
            catch (FidsValidationException ex)
            {
                return Results.NotFound(new { error = ex.Message });
            }
        });

        // A base design as a developer kit, to start a design of one's own from.
        // ?screenType= picks the screen type the kit is for: the same design, with that type's sample data.
        admin.MapGet("/base/{key}/export", (string key, string? screenType, IBaseScreenDesigns baseDesigns, ScreenDesignKit kit) =>
        {
            var design = baseDesigns.Find(key);
            if (design is null)
                return Results.NotFound(new { error = $"There is no base design '{key}'." });
            if (screenType is not null && !design.Supports(screenType))
                return Results.BadRequest(new { error = $"Base design '{key}' has no screen type '{screenType}'." });

            return Results.File(kit.Zip(baseDesigns.GetFiles(key), screenType), "application/zip",
                screenType is null ? $"fids-design-{key}.zip" : $"fids-design-{key}-{screenType}.zip");
        });

        // What a display client shows right now, in the format of the kit's sample data (?sample=).
        admin.MapGet("/live-data/{clientName}", async (
            string clientName, string? lang, ITenantContext tenant, IDisplayClientRegistry displayClients,
            IFlightBoardStore store, IFlightBoardBootstrapper bootstrapper, IFieldMappingRegistry fieldMappings,
            IReferenceDataStore referenceData, ITenantTimeZones timeZones, ITenantTimeZoneLoader timeZoneLoader, IRemarkStyleReader remarkColors, TimeProvider clock,
            IScreenLanguageRegistry screenLanguages, CancellationToken ct) =>
        {
            var display = await displayClients.FindByNameAsync(tenant.TenantId, clientName, ct);
            if (display is null)
                return Results.NotFound(new { error = $"There is no display client '{clientName}'." });

            if (!timeZones.IsKnown(tenant.TenantId))
                await timeZoneLoader.LoadAsync(tenant.TenantId, ct);
            var language = (await screenLanguages.GetAsync(tenant.TenantId, ct)).Resolve(lang, display.Language, clock.GetUtcNow());
            var info = await DisplayInfoBuilder.BuildAsync(
                tenant.TenantId, display, display.IsBank ? 1 : null, null, language, referenceData, timeZones, remarkColors, clock, ct);
            var items = await BoardEndpoints.BuildBoardAsync(
                tenant.TenantId, display.Type, display.ResourceCode, store, bootstrapper, fieldMappings, ct);
            var json = JsonSerializer.Serialize(new { displayInfo = info, items }, _sampleJson);
            return Results.File(Encoding.UTF8.GetBytes(json), "application/json", $"{display.Name}.json");
        });

        return app;
    }

    private static readonly JsonSerializerOptions _sampleJson = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static async Task<IResult> OpenScreenAsync(
        HttpContext ctx, ITenantStore tenantStore, IDisplayClientRegistry displayClients, IScreenDesignResolver resolver,
        IBaseScreenDesigns baseDesigns, ILogger<ScreenDesignResolver> logger, CancellationToken ct)
    {
        var tenant = ctx.Request.Query["tenant"].ToString();
        var name = ctx.Request.Query["name"].ToString();
        string? url = null;
        try
        {
            url = await ResolveUrlAsync(tenant, name, tenantStore, displayClients, resolver, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not look up the screen design of display client {Name} of tenant {TenantId}.", name, tenant);
        }

        // An unknown tenant or client still gets a page: the base design connects, and the hub tells it what is wrong.
        url ??= baseDesigns.All.Count > 0
            ? ScreenDesignUrls.For(tenant, ResolvedScreenDesign.Base(baseDesigns.All[0]))
            : null;
        if (url is null)
            return Results.NotFound();

        ctx.Response.Headers.CacheControl = "no-store";
        return Results.Redirect(url + ctx.Request.QueryString);
    }

    private static async Task<string?> ResolveUrlAsync(
        string tenant, string name, ITenantStore tenantStore, IDisplayClientRegistry displayClients, IScreenDesignResolver resolver,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(tenant) || string.IsNullOrWhiteSpace(name) || !await HasFidsAsync(tenantStore, tenant, ct))
            return null;

        var display = await displayClients.FindByNameAsync(tenant, name, ct);
        if (display is null)
            return null;

        var design = await resolver.ResolveAsync(tenant, display.Type, display.ScreenDesignId, ct);
        return design is null ? null : ScreenDesignUrls.For(tenant, design);
    }

    private static async Task<bool> HasFidsAsync(ITenantStore tenantStore, string tenantId, CancellationToken ct)
    {
        var tenant = await tenantStore.FindAsync(tenantId, ct);
        return tenant is { IsActive: true } && tenant.GetSettingValue(TenantInterfaceSettingConst.FidsConnectionStringKey) is not null;
    }

    private static string? TryNormalize(string? path)
    {
        try
        {
            return string.IsNullOrEmpty(path) ? null : ScreenDesignPackage.NormalizePath(path);
        }
        catch (FidsValidationException)
        {
            return null;
        }
    }

    private static void SandboxHeaders(HttpResponse response, string cacheControl)
    {
        response.Headers.ContentSecurityPolicy = _sandboxPolicy;
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers.CacheControl = cacheControl;
    }

    private static EntityTagHeaderValue ETag(string hash) => new($"\"{hash}\"");
}
