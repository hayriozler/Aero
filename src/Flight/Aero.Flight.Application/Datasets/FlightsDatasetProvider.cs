using Aero.Flight.Application.OpsFlights.Queries;
using Aero.Flight.Contracts.Datasets;
using Aero.Shared.Application;

namespace Aero.Flight.Application.Datasets;

internal sealed class FlightsDatasetProvider(IQueryHandler<GetFlightsQuery, PagedResult<MergedFlightRow>> handler)
{
    public sealed record Result(IReadOnlyList<MergedFlightRow> Rows, bool TooMany);

    public async Task<Result> LoadAsync(DatasetFilters filters, CancellationToken ct)
    {
        var direction = Direction.Normalize(filters.Direction) == "A" ? "Arrival" : "Departure";
        var types = filters.FlightTypeCodes is { Count: > 0 } ? Upper(filters.FlightTypeCodes) : [DatasetLimits.DefaultFlightTypeCode];
        var statuses = filters.Statuses is { Count: > 0 } ? Upper(filters.Statuses) : null;

        var query = new GetFlightsQuery(filters.StartDate, filters.EndDate, [direction], null, null, null, null,
            statuses, types, 1, DatasetLimits.MaxFlightRows);
        var page = await handler.HandleAsync(query, ct);
        if (page.TotalCount > DatasetLimits.MaxFlightRows)
            return new Result([], TooMany: true);

        return new Result([.. page.Items.Select(row => KeepResources(row, filters.Resources))], TooMany: false);
    }

    private static List<string> Upper(IReadOnlyList<string> values) => [.. values.Select(v => v.Trim().ToUpperInvariant())];

    // An empty list keeps all the resource columns; otherwise the columns of the other resources are left empty.
    internal static MergedFlightRow KeepResources(MergedFlightRow row, IReadOnlyList<string>? resources)
    {
        if (resources is not { Count: > 0 })
            return row;

        bool Wants(string resource) => resources.Contains(resource, StringComparer.OrdinalIgnoreCase);
        return row with
        {
            ArrivalGates = Wants(DatasetResources.Gate) ? row.ArrivalGates : null,
            DepartureGates = Wants(DatasetResources.Gate) ? row.DepartureGates : null,
            ArrivalBaggageBelts = Wants(DatasetResources.Belt) ? row.ArrivalBaggageBelts : null,
            DepartureBaggageBelts = Wants(DatasetResources.Belt) ? row.DepartureBaggageBelts : null,
            DepartureCounters = Wants(DatasetResources.Counter) ? row.DepartureCounters : null,
            ArrivalParkPositions = Wants(DatasetResources.ParkPosition) ? row.ArrivalParkPositions : null,
            DepartureParkPositions = Wants(DatasetResources.ParkPosition) ? row.DepartureParkPositions : null,
        };
    }
}
