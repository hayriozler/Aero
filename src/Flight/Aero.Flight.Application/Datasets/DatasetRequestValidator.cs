using Aero.Flight.Contracts.Datasets;

namespace Aero.Flight.Application.Datasets;

public sealed record DatasetLookups(IReadOnlySet<string> StatusCodes, IReadOnlySet<string> FlightTypeCodes);

// Collects every violation, so that the requester fixes them all at once.
internal static class DatasetRequestValidator
{
    private const string _flights = DatasetNames.Flights;

    public static List<DatasetErrorDetail> ValidateShape(
        DatasetRequest request, string headerTenant, string? headerService, string? headerRequestId, DateTimeOffset now)
    {
        var errors = new List<DatasetErrorDetail>();

        if (!Guid.TryParse(request.RequestId, out _))
            errors.Add(new("requestId", DatasetDetailCodes.Invalid, "requestId must be a GUID."));
        else if (headerRequestId is not null && !string.Equals(headerRequestId, request.RequestId, StringComparison.OrdinalIgnoreCase))
            errors.Add(new("requestId", DatasetDetailCodes.Mismatch, "requestId differs from the x-request-id header."));

        if (!string.Equals(request.Tenant, headerTenant, StringComparison.OrdinalIgnoreCase))
            errors.Add(new("tenant", DatasetDetailCodes.Mismatch, "tenant must equal the tenant header."));

        if (request.Reply?.Service is not { Length: > 0 } service)
            errors.Add(new("reply.service", DatasetDetailCodes.Required, "reply.service is required."));
        else if (headerService is not null && !string.Equals(headerService, service, StringComparison.OrdinalIgnoreCase))
            errors.Add(new("reply.service", DatasetDetailCodes.Mismatch, "reply.service differs from the x-reply-service header."));

        switch (request.Dataset)
        {
            case _flights:
                ValidateFlights(request.Filters ?? new DatasetFilters(), errors);
                break;
            case DatasetNames.Metadata:
                ValidateMetadata(request.Filters ?? new DatasetFilters(), errors, now);
                break;
            default:
                errors.Add(new("dataset", DatasetDetailCodes.UnknownValue, $"dataset must be '{_flights}' or '{DatasetNames.Metadata}'."));
                break;
        }

        return errors;
    }

    // The checks that need the tenant's lists.
    public static List<DatasetErrorDetail> ValidateValues(DatasetRequest request, DatasetLookups lookups)
    {
        var errors = new List<DatasetErrorDetail>();
        if (request.Dataset != _flights || request.Filters is not { } filters)
            return errors;

        for (var i = 0; i < (filters.Statuses?.Count ?? 0); i++)
            if (!lookups.StatusCodes.Contains(filters.Statuses![i]))
                errors.Add(new($"filters.statuses[{i}]", DatasetDetailCodes.UnknownValue, $"'{filters.Statuses[i]}' is not a flight status code."));

        for (var i = 0; i < (filters.FlightTypeCodes?.Count ?? 0); i++)
            if (!lookups.FlightTypeCodes.Contains(filters.FlightTypeCodes![i]))
                errors.Add(new($"filters.flightTypeCodes[{i}]", DatasetDetailCodes.UnknownValue, $"'{filters.FlightTypeCodes[i]}' is not a flight type code."));

        return errors;
    }

    private static void ValidateFlights(DatasetFilters filters, List<DatasetErrorDetail> errors)
    {
        if (filters.StartDate is null)
            errors.Add(new("filters.startDate", DatasetDetailCodes.Required, "startDate is required."));
        if (filters.EndDate is null)
            errors.Add(new("filters.endDate", DatasetDetailCodes.Required, "endDate is required."));
        if (filters.StartDate is { } start && filters.EndDate is { } end)
        {
            var days = end.DayNumber - start.DayNumber;
            if (days < 0)
                errors.Add(new("filters.endDate", DatasetDetailCodes.EndBeforeStart, "endDate is before startDate."));
            else if (days > DatasetLimits.MaxRangeDays)
                errors.Add(new("filters.endDate", DatasetDetailCodes.RangeTooLong,
                    $"endDate is {days} days after startDate; the maximum is {DatasetLimits.MaxRangeDays}."));
        }

        if (filters.Direction is null)
            errors.Add(new("filters.direction", DatasetDetailCodes.Required, "direction is required: A or D."));
        else if (Direction.Normalize(filters.Direction) is null)
            errors.Add(new("filters.direction", DatasetDetailCodes.UnknownValue, "direction must be A or D."));

        CheckList(filters.Statuses, "filters.statuses", DatasetLimits.MaxStatuses, errors);
        CheckList(filters.FlightTypeCodes, "filters.flightTypeCodes", DatasetLimits.MaxStatuses, errors);
        CheckList(filters.Resources, "filters.resources", DatasetResources.All.Count, errors);
        for (var i = 0; i < (filters.Resources?.Count ?? 0); i++)
            if (!DatasetResources.All.Contains(filters.Resources![i], StringComparer.OrdinalIgnoreCase))
                errors.Add(new($"filters.resources[{i}]", DatasetDetailCodes.UnknownValue,
                    $"'{filters.Resources[i]}' is not a resource; use {string.Join(", ", DatasetResources.All)}."));
    }

    private static void ValidateMetadata(DatasetFilters filters, List<DatasetErrorDetail> errors, DateTimeOffset now)
    {
        CheckList(filters.Names, "filters.names", DatasetLimits.MaxNames, errors);
        for (var i = 0; i < (filters.Names?.Count ?? 0); i++)
            if (!MetadataDatasetNames.All.Contains(filters.Names![i], StringComparer.OrdinalIgnoreCase))
                errors.Add(new($"filters.names[{i}]", DatasetDetailCodes.UnknownValue, $"'{filters.Names[i]}' is not a metadata dataset."));

        if (filters.Since is { } since)
            errors.Add(new("filters.since", since > now ? DatasetDetailCodes.Invalid : DatasetDetailCodes.NotSupported,
                since > now ? "since must not be in the future." : "since is not supported yet; leave it out."));
    }

    private static void CheckList(IReadOnlyList<string>? values, string field, int max, List<DatasetErrorDetail> errors)
    {
        if (values is null)
            return;
        if (values.Count > max)
            errors.Add(new(field, DatasetDetailCodes.TooMany, $"at most {max} values."));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < values.Count; i++)
            if (!seen.Add(values[i] ?? string.Empty))
                errors.Add(new($"{field}[{i}]", DatasetDetailCodes.Duplicate, $"'{values[i]}' is listed twice."));
    }
}

internal static class Direction
{
    public static string? Normalize(string? value) => value?.Trim().ToUpperInvariant() switch { "A" => "A", "D" => "D", _ => null };
}
