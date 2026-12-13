using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

/// <summary>
/// The full flight date on a real PostgreSQL database, where the unique indexes are. The messages of the two years differ in a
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

    [Fact(DisplayName = "Same tag, flight and ddMMM a year apart: two departure bags and two passengers, each with its own full date")]
    public async Task A_year_apart_gives_two_departure_bags()
    {
        await using var db = await CreateAsync();
        await SendAsync(db, BsmText(V, F, _onward, N1, P, ".S/Y/12A/C/001"), T0);
        await SendAsync(db, BsmText(V, F, _onward, N1, P, ".S/Y/14C/C/001"), T0.AddYears(1));

        var bags = await db.ParsedDepartureBaggages.Include(b => b.Passenger).Include(b => b.Onwards).OrderBy(b => b.Id).ToListAsync(Ct);
        Check.SequenceEqual([_day, _nextYear], bags.Select(b => b.FlightDay!.Value), "One bag per year.");
        Check.SequenceEqual(["12NOV", "12NOV"], bags.Select(b => b.FlightDate), "The message text is kept.");
        Check.SequenceEqual(["12A", "14C"], bags.Select(b => b.Passenger!.SeatNumber), "Last year's passenger is not overwritten.");
        Check.SequenceEqual(["N|JOHN DOE|LH400/2026-11-12", "N|JOHN DOE|LH400/2027-11-12"], bags.Select(b => b.Passenger!.PassengerKey), "Key with the full date.");
        Check.SequenceEqual([new DateOnly(2026, 11, 13), new DateOnly(2027, 11, 13)], bags.Select(b => b.Onwards.Single().FlightDay!.Value), "Onward flight date.");
        Check.SequenceEqual([_day, _nextYear], await db.DepartureBaggageEvents.OrderBy(e => e.Id).Select(e => e.FlightDay!.Value).ToListAsync(Ct), "Events.");
    }

    [Fact(DisplayName = "Same tag, inbound flight and ddMMM a year apart: two arrival bags")]
    public async Task A_year_apart_gives_two_arrival_bags()
    {
        await using var db = await CreateAsync();
        await SendAsync(db, BsmText(_term, _inbound, N1, P, ".S/Y/12A/C/001"), T0);
        await SendAsync(db, BsmText(_term, _inbound, N1, P, ".S/Y/14C/C/001"), T0.AddYears(1));

        DateOnly[] expected = [new(2026, 11, 11), new(2027, 11, 11)];
        Check.SequenceEqual(expected, await db.ParsedArrivalBaggages.OrderBy(b => b.Id).Select(b => b.FlightDay!.Value).ToListAsync(Ct), "One bag per year.");
        Check.SequenceEqual(expected, await db.ArrivalBaggageEvents.OrderBy(e => e.Id).Select(e => e.FlightDay!.Value).ToListAsync(Ct), "Events.");
        Check.Equal(2, await db.ParsedPassengers.CountAsync(Ct), "Two passengers.");
    }

    [Fact(DisplayName = "Same flight and ddMMM a year apart: two flights, and next year's FOM leaves the closed flight closed")]
    public async Task A_year_apart_gives_two_flights()
    {
        await using var db = await CreateAsync();
        await SendAsync(db, BcmText("FCM", V, F), T0);
        await SendAsync(db, BcmText("FOM", ".V/7LFRA/1", F), T0.AddYears(1));

        var flights = await db.ParsedDepartureFlights.OrderBy(f => f.Id).ToListAsync(Ct);
        Check.SequenceEqual([_day, _nextYear], flights.Select(f => f.FlightDay!.Value), "One flight per year.");
        Check.SequenceEqual([FlightState.Closed, FlightState.Open], flights.Select(f => f.State), "Each keeps its own state.");
        Check.SequenceEqual([_day, _nextYear], await db.DepartureFlightEvents.OrderBy(e => e.Id).Select(e => e.FlightDay!.Value).ToListAsync(Ct), "Flight events.");
        Check.SequenceEqual([_day, _nextYear], await db.DepartureBaggageEvents.OrderBy(e => e.Id).Select(e => e.FlightDay!.Value).ToListAsync(Ct), "The BCM bag events too.");
    }

    [Fact(DisplayName = "A flight on 01JAN: the BSM before New Year and the BUM after it find the same bag")]
    public async Task New_year_does_not_split_a_bag()
    {
        await using var db = await CreateAsync();
        const string flight = ".F/LH400/01JAN/JFK/Y";
        var newYearsEve = new DateTime(2026, 12, 31, 22, 0, 0, DateTimeKind.Utc);
        await SendAsync(db, BsmText(V, flight, N1, P), newYearsEve);
        await SendAsync(db, Build("BUM", null, NativeNewLine, V, flight, N1), newYearsEve.AddHours(4));

        var bag = await db.ParsedDepartureBaggages.SingleAsync(Ct);
        Check.True(bag.FlightDay == new DateOnly(2027, 1, 1) && bag.Status == BaggageStatus.Unloaded, "One bag, unloaded.");
    }

    [Fact(DisplayName = "A message without a flight has no full date; the unique index still allows one such bag per tag")]
    public async Task No_flight_has_no_day_and_stays_unique()
    {
        await using var db = await CreateAsync();
        await SendAsync(db, Build("BPM", null, NativeNewLine, V, ".J/R/50377/T4103/23JAN/183533L/T4C3", ".B/NAL/0220123456001"), T0);

        var bag = await db.ParsedDepartureBaggages.SingleAsync(Ct);
        Check.True(bag.FlightDay is null && bag.FlightDate.Length == 0, "No date.");
        await using var other = PostgresFixture.CreateContext(db.Database.GetConnectionString()!);
        other.ParsedDepartureBaggages.Add(ParsedDepartureBaggage.Create(bag.TagNumber, "", "", "", null, 99, T0, 0));
        await Assert.ThrowsAsync<DbUpdateException>(() => other.SaveChangesAsync(Ct));
    }

    [Fact(DisplayName = "The departure, arrival and flight event feeds and the flight list carry FlightDay next to FlightDate")]
    public async Task Responses_carry_the_flight_day()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        using var factory = new ApiFactory(removeProcessingService: true, cs);
        using var client = factory.CreateClient();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TextMessageParserDbContext>();
            await SendAsync(db, BsmText(V, F, N1, P), T0);
            await SendAsync(db, BsmText(_term, _inbound, N2, P), T0);
            await SendAsync(db, BcmText("FOM", V, F), T0);
        }

        var departure = await client.GetFromJsonAsync<List<ParsedMessageResponse>>("/api/parsedmessages", Ct);
        Check.True(departure![0].FlightDay == _day && departure[0].FlightDate == "12NOV", "Departure feed.");
        var arrival = await client.GetFromJsonAsync<List<ArrivalBaggageEventResponse>>("/api/arrivalbaggageevents", Ct);
        Check.True(arrival!.Single().FlightDay == new DateOnly(2026, 11, 11), "Arrival feed.");
        var events = await client.GetFromJsonAsync<List<FlightEventResponse>>("/api/flightevents", Ct);
        Check.True(events!.Single().FlightDay == _day, "Flight event feed.");
        var flights = await client.GetFromJsonAsync<List<ParsedFlightResponse>>("/api/parsedflights", Ct);
        Check.True(flights!.Single().FlightDay == _day, "Flight list.");
    }
}
