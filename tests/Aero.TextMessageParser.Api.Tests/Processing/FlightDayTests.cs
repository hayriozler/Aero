using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

/// <summary>
/// The full flight date on a real PostgreSQL database. The messages of the two years differ in a
/// detail: the same text received twice is one message, whenever it arrives.
/// </summary>
[Trait("Kind", "Postgres")]
public class FlightDayTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string _onward = ".O/LH410/13NOV/LAX/Y";
    private const string _term = ".V/1XFRA";
    private const string _inbound = ".I/LH100/11NOV/JFK/Y";

    private static readonly DateOnly _day = new(2026, 11, 12);
    private static readonly DateOnly _nextYear = new(2027, 11, 12);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<TextMessageParserDbContext> CreateAsync() => PostgresFixture.CreateContext(await postgres.CreateMigratedDatabaseAsync());

    [Fact(DisplayName = "Same tag, flight and ddMMM a year apart: each event has its own full date, the onward flight too")]
    public async Task A_year_apart_gives_two_departure_dates()
    {
        await using var db = await CreateAsync();
        await SendAsync(db, BsmText(V, F, _onward, N1, P, ".S/Y/12A/C/001"), T0);
        await SendAsync(db, BsmText(V, F, _onward, N1, P, ".S/Y/14C/C/001"), T0.AddYears(1));

        var events = await db.DepartureBaggageEvents.OrderBy(e => e.Id).ToListAsync(Ct);
        Check.SequenceEqual([_day, _nextYear], events.Select(e => e.FlightDay!.Value), "Events.");
        Check.SequenceEqual(["12NOV", "12NOV"], events.Select(e => e.FlightDate), "The message text is kept.");
    }

    [Fact(DisplayName = "Same tag, inbound flight and ddMMM a year apart: two arrival dates")]
    public async Task A_year_apart_gives_two_arrival_dates()
    {
        await using var db = await CreateAsync();
        await SendAsync(db, BsmText(_term, _inbound, N1, P, ".S/Y/12A/C/001"), T0);
        await SendAsync(db, BsmText(_term, _inbound, N1, P, ".S/Y/14C/C/001"), T0.AddYears(1));

        DateOnly[] expected = [new(2026, 11, 11), new(2027, 11, 11)];
        Check.SequenceEqual(expected, await db.ArrivalBaggageEvents.OrderBy(e => e.Id).Select(e => e.FlightDay!.Value).ToListAsync(Ct), "Events.");
    }

    [Fact(DisplayName = "Same flight and ddMMM a year apart: two flights, next year's event takes no destination from this year's")]
    public async Task A_year_apart_gives_two_flights()
    {
        await using var db = await CreateAsync();
        await SendAsync(db, BcmText("FCM", V, F), T0);
        await SendAsync(db, BcmText("FOM", ".V/7LFRA/1", ".F/LH400/12NOV"), T0.AddYears(1));

        var events = await db.DepartureFlightEvents.OrderBy(e => e.Id).ToListAsync(Ct);
        Check.SequenceEqual([_day, _nextYear], events.Select(e => e.FlightDay!.Value), "Flight events.");
        Check.SequenceEqual([1, 0], events.Select(e => e.Destinations.Count), "Another flight.");
        Check.SequenceEqual([_day, _nextYear], await db.DepartureBaggageEvents.OrderBy(e => e.Id).Select(e => e.FlightDay!.Value).ToListAsync(Ct), "The BCM bag events too.");
    }

    [Fact(DisplayName = "A flight on 01JAN: the BSM before New Year and the BUM after it name the same date")]
    public async Task New_year_does_not_split_a_flight()
    {
        await using var db = await CreateAsync();
        const string flight = ".F/LH400/01JAN/JFK/Y";
        var newYearsEve = new DateTime(2026, 12, 31, 22, 0, 0, DateTimeKind.Utc);
        await SendAsync(db, BsmText(V, flight, N1, P), newYearsEve);
        await SendAsync(db, Build("BUM", null, NativeNewLine, V, flight, N1), newYearsEve.AddHours(4));

        var days = await db.DepartureBaggageEvents.Select(e => e.FlightDay).ToListAsync(Ct);
        Check.SequenceEqual([new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 1)], days.Select(d => d!.Value), "Same date.");
    }

    [Fact(DisplayName = "A message without a flight has no full date")]
    public async Task No_flight_has_no_day()
    {
        await using var db = await CreateAsync();
        await SendAsync(db, Build("BPM", null, NativeNewLine, V, ".J/R/50377/T4103/23JAN/183533L/T4C3", ".B/NAL/0220123456001"), T0);

        var e = await db.DepartureBaggageEvents.SingleAsync(Ct);
        Check.True(e.FlightDay is null && e.FlightDate.Length == 0, "No date.");
    }

    [Fact(DisplayName = "The departure, arrival and flight event messages carry FlightDay next to FlightDate")]
    public async Task Responses_carry_the_flight_day()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await SendAsync(db, BsmText(V, F, N1, P), T0);
        await SendAsync(db, BsmText(_term, _inbound, N2, P), T0);
        await SendAsync(db, BcmText("FOM", V, F), T0);

        var published = await CapturingPublisher.PublishAllAsync(cs);

        Check.True(published.Departures[0].FlightDay == _day && published.Departures[0].FlightDate == "12NOV", "Departure message.");
        Check.True(published.Arrivals.Single().FlightDay == new DateOnly(2026, 11, 11), "Arrival message.");
        Check.True(published.Flights.Single().FlightDay == _day, "Flight event message.");
    }
}
