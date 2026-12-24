using Aero.Flight.Application.Settings;
using Aero.Flight.Contracts.Settings;
using Aero.Flight.Domain.Identity;
using Aero.Shared.WebUtilities;

namespace Aero.Flight.Api.Endpoints.Settings;

public static class SettingEndpoints
{
    public static IEndpointRouteBuilder MapSettingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/settings")
            .WithTags("Settings");

        group.MapGet("/", async (ISettingsService service, HttpContext ctx, CancellationToken ct) =>
            ApiResult.Ok(ctx, await service.ListAsync(ct)))
            .RequireAuthorization(FlightPermissions.SettingsView);

        group.MapPost("/", async (SettingRequest request, ISettingsService service, HttpContext ctx, CancellationToken ct) =>
            ToResult(ctx, request.Name, await service.CreateAsync(request, ct)))
            .RequireAuthorization(FlightPermissions.SettingsCreate);

        group.MapPut("/{name}", async (string name, SettingRequest request, ISettingsService service, HttpContext ctx, CancellationToken ct) =>
            ToResult(ctx, name, await service.UpdateAsync(name, request, ct)))
            .RequireAuthorization(FlightPermissions.SettingsUpdate);

        group.MapDelete("/{name}", async (string name, ISettingsService service, HttpContext ctx, CancellationToken ct) =>
        {
            var result = await service.DeleteAsync(name, ct);
            return result.Status == SettingSaveStatus.Saved ? ApiResult.NoContent(ctx) : ToResult(ctx, name, result);
        }).RequireAuthorization(FlightPermissions.SettingsDelete);

        return app;
    }

    private static IResult ToResult(HttpContext ctx, string name, SettingSaveResult result) => result switch
    {
        { Status: SettingSaveStatus.Saved, Setting: { } setting } => ApiResult.Ok(ctx, setting),
        { Status: SettingSaveStatus.NotFound } => ApiResult.NotFound(ctx, "SETTING_NOT_FOUND", $"Setting {name} not found."),
        { Status: SettingSaveStatus.ReadOnly or SettingSaveStatus.Duplicate } => ApiResult.Conflict(ctx, "SETTING_CONFLICT", result.Error ?? "Conflict."),
        _ => ApiResult.BadRequest(ctx, "SETTING_INVALID", result.Error ?? "The setting is not valid."),
    };
}
