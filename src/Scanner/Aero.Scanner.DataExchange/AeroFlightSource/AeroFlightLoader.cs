using Aero.Scanner.Application.Flights;
using Aero.Scanner.Domain.Aggregates.Mappings;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

/// <summary>The flights of a start-up load, or why there are none. Retry is false for an error that asking again cannot cure.</summary>
internal sealed record FlightLoad(IReadOnlyList<SyncedFlight>? Flights, DateTimeOffset RequestedAt, bool Retry, string? Error);

// Asks Flight for the flights of the window over RabbitMQ (one request per direction), the same rows GET /api/flights returned.
internal sealed class AeroFlightLoader(IFlightDatasetClient client, TimeProvider clock, ILogger<AeroFlightLoader> logger)
{
    private static readonly string[] _directions = [FlightStatusMap.Arrival, FlightStatusMap.Departure];

    public async Task<FlightLoad> LoadAsync(string tenantId, CancellationToken ct)
    {
        // Taken before the requests: a live update that arrives after this is newer than the answer may be.
        var requestedAt = clock.GetUtcNow();
        // The tenant's time zone is only known from the reply, so the window is cut on the UTC date.
        var today = DateOnly.FromDateTime(requestedAt.UtcDateTime);
        var from = today.AddDays(-AeroFlightSourceOptions.DatasetWindowDays);
        var to = today.AddDays(AeroFlightSourceOptions.DatasetWindowDays);
        var result = new List<SyncedFlight>();

        foreach (var direction in _directions)
        {
            var reply = await client.RequestFlightsAsync(tenantId, direction == FlightStatusMap.Arrival ? "A" : "D", from, to, ct);
            if (!reply.IsCompleted)
            {
                logger.LogError("Flight did not give the {Direction} flights of tenant {TenantId}: {Code}.", direction, tenantId, reply.ErrorCode);
                return new FlightLoad(null, requestedAt, reply.Retryable, reply.ErrorCode);
            }

            result.AddRange(reply.Rows!.Select(r => ToFlight(r, direction)).OfType<SyncedFlight>());
        }

        return new FlightLoad(result, requestedAt, Retry: false, Error: null);
    }

    internal static SyncedFlight? ToFlight(FlightDatasetRow r, string direction)
    {
        var arrival = direction == FlightStatusMap.Arrival;
        var id = arrival ? r.ArrivalId : r.DepartureId;
        // The BRS works with IATA codes, as baggage messages and handling contracts do. The other code is Aero Flight's own key.
        var iata = arrival ? r.ArrivalAirlineIataCode : r.DepartureAirlineIataCode;
        var airline = string.IsNullOrEmpty(iata) ? arrival ? r.ArrivalAirlineCode : r.DepartureAirlineCode : iata;
        var number = arrival ? r.ArrivalFlightNumber : r.DepartureFlightNumber;
        var scheduled = arrival ? r.Sta : r.Std;
        if (id is null || airline is null || number is null || scheduled is null)
            return null;

        // The rows list every belt of the flight, so a flight without one clears it.
        var belts = (arrival ? r.ArrivalBaggageBelts : r.DepartureBaggageBelts) ?? string.Empty;

        return new SyncedFlight(
            direction, id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), airline, number,
            scheduled.Value.UtcDateTime, (arrival ? r.Eta : r.Etd)?.UtcDateTime,
            arrival ? r.OriginAirportCode : r.DestinationAirportCode,
            arrival ? r.ArrivalStatus : r.DepartureStatus,
            arrival ? r.ArrivalTerminalCode : r.DepartureTerminalCode,
            r.Registration,
            arrival ? r.ArrivalParkPositions : r.DepartureParkPositions,
            belts,
            arrival ? r.ArrivalCountryType : r.DepartureCountryType,
            arrival ? r.PreviousAirportCode : r.NextAirportCode);
    }

}
