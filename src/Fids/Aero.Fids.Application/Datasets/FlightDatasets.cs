using Aero.Fids.Domain.Flights;
using Aero.Fids.Domain.ReferenceData;
using Aero.Flight.Contracts.Datasets;
using Aero.Shared.Domain;

namespace Aero.Fids.Application.Datasets;

/// <summary>The data of a metadata reply: one list per name. Wire names are lower case; the match is not case sensitive.</summary>
public sealed record ReferenceDatasetData(
    IReadOnlyList<AirportInfo>? Airports,
    IReadOnlyList<AirlineInfo>? Airlines,
    IReadOnlyList<CountryInfo>? Countries,
    IReadOnlyList<TerminalInfo>? Terminals,
    IReadOnlyList<ResourceInfo>? Gates,
    IReadOnlyList<ResourceInfo>? Counters,
    IReadOnlyList<ResourceInfo>? ArrivalBelts,
    IReadOnlyList<ResourceInfo>? DepartureBelts,
    IReadOnlyList<ResourceInfo>? ParkPositions);

public static class FlightDatasetRequests
{
    /// <summary>Yesterday to tomorrow: two days apart, inside the 3 day rule. Yesterday is in because a flight dated then can be timed today.</summary>
    public static DatasetFilters Flights(string flightType, DateOnly today) => new(
        StartDate: today.AddDays(-1),
        EndDate: today.AddDays(1),
        Direction: flightType == FlightTypes.Arrival ? "A" : "D",
        FlightTypeCodes: [DatasetLimits.DefaultFlightTypeCode],
        Statuses: [], // all: the live path takes every status, and a restart must not lose boarding or delayed flights
        Resources: []); // all

    public static DatasetFilters Metadata() => new(Names: [.. MetadataDatasetNames.All]);

    public static Task<DatasetResult<List<MergedFlightRow>>> RequestFlightsAsync(
        this IDatasetClient client, string tenantId, string flightType, DateOnly today, CancellationToken ct) =>
        client.RequestAsync<List<MergedFlightRow>>(tenantId, DatasetNames.Flights, Flights(flightType, today), ct);

    public static Task<DatasetResult<ReferenceDatasetData>> RequestMetadataAsync(
        this IDatasetClient client, string tenantId, CancellationToken ct) =>
        client.RequestAsync<ReferenceDatasetData>(tenantId, DatasetNames.Metadata, Metadata(), ct);
}
