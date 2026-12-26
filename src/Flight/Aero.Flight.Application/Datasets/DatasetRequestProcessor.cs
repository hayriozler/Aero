using System.Data.Common;
using System.Text.Json;
using Aero.Flight.Application.Interfaces;
using Aero.Flight.Contracts.Datasets;
using Aero.Flight.Domain.Metadatas;
using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aero.Flight.Application.Datasets;

// What a consumer hands over: the message body and the headers it came with.
public sealed record DatasetRequestInput(string Tenant, ReadOnlyMemory<byte> Body, string? RequestId, string? Service);

public interface IDatasetRequestProcessor
{
    // Null when no reply can be addressed: the request names no GUID id or no allowed service.
    Task<DatasetReplyMessage?> ProcessAsync(DatasetRequestInput input, CancellationToken ct);
}

internal sealed class DatasetRequestProcessor(
    IServiceScopeFactory scopeFactory, ITenantStore tenantStore, IOptions<DatasetOptions> options, TimeProvider clock,
    ILogger<DatasetRequestProcessor> logger)
    : IDatasetRequestProcessor
{
    private readonly DatasetReplyBuilder _replies = new(clock);

    public async Task<DatasetReplyMessage?> ProcessAsync(DatasetRequestInput input, CancellationToken ct)
    {
        var request = Parse(input.Body.Span);
        var requestId = Guid.TryParse(input.RequestId, out var headerId) ? headerId.ToString()
            : Guid.TryParse(request?.RequestId, out var bodyId) ? bodyId.ToString() : null;
        var service = (input.Service ?? request?.Reply?.Service)?.Trim().ToLowerInvariant();
        if (requestId is null || service is null || !options.Value.AllowedServices.Contains(service, StringComparer.OrdinalIgnoreCase))
        {
            logger.LogWarning("Dropping a dataset request of tenant {Tenant} that cannot be answered: no usable id or service.", input.Tenant);
            return null;
        }

        var dataset = request?.Dataset ?? string.Empty;
        DatasetReplyMessage Fail(string code, string message, IReadOnlyList<DatasetErrorDetail>? details = null) =>
            _replies.Failure(service, requestId, input.Tenant, dataset, code, message, details);

        if (request is null)
            return Fail(DatasetErrorCodes.InvalidRequest, "The request is not valid JSON of the dataset request.");
        if (request.SchemaVersion != DatasetLimits.SchemaVersion)
            return Fail(DatasetErrorCodes.UnsupportedSchema, $"schemaVersion {request.SchemaVersion} is not supported; use {DatasetLimits.SchemaVersion}.");

        var shape = DatasetRequestValidator.ValidateShape(request, input.Tenant, input.Service, input.RequestId, clock.GetUtcNow());
        if (shape.Count > 0)
            return Fail(DatasetErrorCodes.ValidationFailed, "The request is not valid. See details.", shape);

        var tenant = await tenantStore.FindAsync(input.Tenant, ct);
        if (tenant is null)
            return Fail(DatasetErrorCodes.TenantNotFound, $"Tenant '{input.Tenant}' is not known.");
        if (!tenant.IsActive)
            return Fail(DatasetErrorCodes.TenantInactive, $"Tenant '{input.Tenant}' is not active.");
        if (service == DatasetServices.Scanner && !HasFlightInterface(tenant))
            return Fail(DatasetErrorCodes.NotAllowed, $"Tenant '{input.Tenant}' has no flight interface for the scanner.");

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            sp.GetRequiredService<ITenantContext>().Set(tenant);

            var lookups = await LoadLookupsAsync(sp.GetRequiredService<IFlightDbContext>(), request.Dataset == DatasetNames.Flights, ct);
            var values = DatasetRequestValidator.ValidateValues(request, lookups);
            if (values.Count > 0)
                return Fail(DatasetErrorCodes.ValidationFailed, "The request is not valid. See details.", values);

            var timeZone = await sp.GetRequiredService<IAeroConfigManager>().GetAsync("Display.TimeZone", ct) ?? "UTC";
            var filters = request.Filters ?? new DatasetFilters();
            if (request.Dataset == DatasetNames.Flights)
            {
                var flights = await sp.GetRequiredService<FlightsDatasetProvider>().LoadAsync(filters, ct);
                return flights.TooMany
                    ? Fail(DatasetErrorCodes.ResultTooLarge, "More than 1000 flights match. Narrow the window or the filters.")
                    : _replies.Success(service, requestId, input.Tenant, dataset, timeZone, flights.Rows.Count, null, flights.Rows);
            }

            var metadata = await sp.GetRequiredService<MetadataDatasetProvider>().LoadAsync(filters, ct);
            var counts = metadata.ToDictionary(m => m.Key, m => m.Value.Count);
            return _replies.Success(service, requestId, input.Tenant, dataset, timeZone, counts.Values.Sum(), counts, metadata);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var temporary = ex is DbException or TimeoutException or IOException || ex.InnerException is DbException;
            logger.LogError("Dataset request {RequestId} of tenant {Tenant} failed: {ExceptionType}.", requestId, input.Tenant, ex.GetType().Name);
            return temporary
                ? Fail(DatasetErrorCodes.Unavailable, "Flight could not read its data now. Try again later.")
                : Fail(DatasetErrorCodes.InternalError, "Flight failed to answer. Try again later.");
        }
    }

    private static DatasetRequest? Parse(ReadOnlySpan<byte> body)
    {
        try
        {
            return JsonSerializer.Deserialize<DatasetRequest>(body, DatasetJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool HasFlightInterface(TenantInfo tenant) =>
        tenant.TenantInterfaces?.Any(i => string.Equals(i.InterfaceCode, TenantInterfaceSettingConst.FlightInterfaceCodeKey, StringComparison.OrdinalIgnoreCase)) == true;

    private static async Task<DatasetLookups> LoadLookupsAsync(IFlightDbContext db, bool needed, CancellationToken ct)
    {
        if (!needed)
            return new DatasetLookups(new HashSet<string>(), new HashSet<string>());
        var statuses = await db.Query<FlightStatus>().Select(s => s.Code).ToListAsync(ct);
        var types = await db.Query<FlightType>().Select(t => t.Code).ToListAsync(ct);
        return new DatasetLookups(new HashSet<string>(statuses, StringComparer.OrdinalIgnoreCase), new HashSet<string>(types, StringComparer.OrdinalIgnoreCase));
    }
}

public static class DatasetServiceCollectionExtensions
{
    public static IServiceCollection AddDatasetMessaging(this IServiceCollection services)
    {
        services.AddOptions<DatasetOptions>();
        services.AddScoped<FlightsDatasetProvider>();
        services.AddScoped<MetadataDatasetProvider>();
        services.AddSingleton<IDatasetRequestProcessor, DatasetRequestProcessor>();
        return services;
    }
}
