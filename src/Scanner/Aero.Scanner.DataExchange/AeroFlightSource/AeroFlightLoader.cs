using System.Net.Http.Headers;
using Aero.Scanner.Application.Flights;
using Aero.Scanner.Domain.Aggregates.Mappings;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

// Reads the flights of the window (today and 2 days either side) from the Flight REST API, the same list FIDS loads.
internal sealed class AeroFlightLoader(IHttpClientFactory httpFactory, AeroFlightApiSessions sessions, TimeProvider clock, ILogger<AeroFlightLoader> logger)
{
    private const int _pageSize = 1000;
    private static readonly string[] _directions = [FlightStatusMap.Arrival, FlightStatusMap.Departure];

    public async Task<IReadOnlyList<SyncedFlight>?> LoadAsync(string tenantId, CancellationToken ct)
    {
        var session = await sessions.GetAsync(tenantId, ct);
        if (session is null)
            return null;

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), ZoneOf(session.TimeZone)).DateTime);
        var from = today.AddDays(-AeroFlightSourceOptions.WindowDays);
        var to = today.AddDays(AeroFlightSourceOptions.WindowDays);
        var http = httpFactory.CreateClient(AeroFlightApiSessions.HttpClientName);
        var result = new List<SyncedFlight>();

        foreach (var direction in _directions)
        {
            for (var page = 1; ; page++)
            {
                var url = $"/{tenantId}/api/flights?fromDate={from:yyyy-MM-dd}&toDate={to:yyyy-MM-dd}&direction={direction}&flightType=J&page={page}&pageSize={_pageSize}";
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
                using var response = await http.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                {
                    logger.LogError("GET {Url} returned {StatusCode}.", url, (int)response.StatusCode);
                    if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                        sessions.Invalidate(tenantId);
                    return null;
                }

                var envelope = await response.Content.ReadFromJsonAsync<AeroFlightEnvelope<List<Row>>>(cancellationToken: ct);
                var rows = envelope?.Data ?? [];
                result.AddRange(rows.Select(r => ToFlight(r, direction)).OfType<SyncedFlight>());

                if (envelope?.Pagination is not { } pagination || page * pagination.PageSize >= pagination.TotalCount || rows.Count == 0)
                    break;
            }
        }

        return result;
    }

    private static SyncedFlight? ToFlight(Row r, string direction)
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

    private static TimeZoneInfo ZoneOf(string id) => TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : TimeZoneInfo.Utc;

    private sealed record Row(
        long? ArrivalId, long? DepartureId, string? ArrivalAirlineCode, string? ArrivalFlightNumber, string? DepartureAirlineCode,
        string? DepartureFlightNumber, string? ArrivalStatus, string? DepartureStatus, DateTimeOffset? Sta, DateTimeOffset? Eta,
        DateTimeOffset? Std, DateTimeOffset? Etd, string? Registration, string? OriginAirportCode, string? DestinationAirportCode,
        string? ArrivalTerminalCode, string? DepartureTerminalCode, string? ArrivalBaggageBelts, string? DepartureBaggageBelts,
        string? ArrivalParkPositions, string? DepartureParkPositions, string? ArrivalCountryType, string? DepartureCountryType,
        string? ArrivalAirlineIataCode, string? DepartureAirlineIataCode, string? PreviousAirportCode, string? NextAirportCode);
}
