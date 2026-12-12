using Aero.Scanner.Application.TextMessages;
using Aero.Scanner.Application.Validators;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.Mappings;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aero.Scanner.Tests.TextMessageParser;

/// <summary>Arrival bags of flights with a configured number of days between departure and arrival (PostgreSQL, Docker).</summary>
[Trait("Kind", "Postgres")]
public class ArrivalDayOffsetTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private const string _tag = "0220123456";
    private static readonly DateOnly _day = new(2026, 11, 12);
    private static readonly DateTime _received = new(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ArrivalBaggageEventResponse Message(string type, long id, DateOnly? day, string flightDate = "12NOV", string seat = "12A",
        string number = "100", string origin = "JFK") =>
        new(id, id, type, _received, null, 'X', "IST", "TK", number, flightDate, origin, 'Y', _tag, null, [],
            type == "BSMDEL" ? null : new ParsedPassengerResponse('C', "DOE/JOHN", "001", "123", 'Y', null, seat), null, _received, day);

    private static ArrivalBaggageEventResponse Bsm(long id = 1) => Message("BSM", id, _day);
    private static ArrivalBaggageEventResponse Chg(long id = 2) => Message("BSMCHG", id, _day, seat: "14C");
    private static ArrivalBaggageEventResponse Del(long id = 3) => Message("BSMDEL", id, _day);

    private static async Task<ApplyOutcome> ApplyAsync(string cs, ArrivalBaggageEventResponse e)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await new ParsedMessageApplier(db, NullLogger<ParsedMessageApplier>.Instance).ApplyArrivalBagEventAsync(e, Ct);
    }

    // An arrival of TK100 the given number of days after 12 November; its remote id is that number.
    private static async Task SeedArrivalAsync(string cs, int daysAfter, string origin = "JFK", string? remoteId = null)
    {
        var date = _day.AddDays(daysAfter);
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        db.ArrivalFlightSet.Add(ArrivalFlight.Create(remoteId ?? daysAfter.ToString(), "TK", "100", origin, origin,
            date.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc), date, null));
        await db.SaveChangesAsync(Ct);
    }

    private static async Task ConfigureAsync(string cs, int days, string airline = "TK", string number = "100")
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        db.ArrivalDayOffsetSet.Add(ArrivalDayOffset.Create(airline, number, days));
        await db.SaveChangesAsync(Ct);
    }

    // "remote id of the flight: live|deleted" for every bag row, in flight order.
    private static async Task<List<string>> BagsAsync(string cs)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var rows = await db.ArrivalBagSet
            .Join(db.ArrivalFlightSet, b => b.FlightPassenger.FlightId, f => f.Id, (b, f) => new { f.RemoteSystemId, b.IsDeleted })
            .ToListAsync(Ct);
        return [.. rows.Select(r => r.RemoteSystemId + (r.IsDeleted ? ":deleted" : ":live")).Order(StringComparer.Ordinal)];
    }

    private async Task<string> DatabaseAsync(params int[] arrivals)
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        foreach (var daysAfter in arrivals)
            await SeedArrivalAsync(cs, daysAfter);
        return cs;
    }

    [Fact(DisplayName = "A daily overnight flight: with +1 configured the bag goes to tomorrow's arrival, not to today's, which left yesterday")]
    public async Task Daily_overnight()
    {
        var cs = await DatabaseAsync(0, 1);
        await ConfigureAsync(cs, 1);

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bsm()));
        Assert.Equal(["1:live"], await BagsAsync(cs));
    }

    [Theory(DisplayName = "The configured offset picks the arrival date, also the day before and two days after")]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(2)]
    public async Task Offsets(int days)
    {
        var cs = await DatabaseAsync(-1, 0, 1, 2);
        await ConfigureAsync(cs, days);

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bsm()));
        Assert.Equal([days + ":live"], await BagsAsync(cs));
    }

    [Fact(DisplayName = "While the configured arrival is not in the BRS the message waits; no neighbouring date takes the bag")]
    public async Task Configured_arrival_missing()
    {
        var cs = await DatabaseAsync(0, 2);
        await ConfigureAsync(cs, 1);

        Assert.Equal(ApplyOutcome.Deferred, await ApplyAsync(cs, Bsm()));
        Assert.Empty(await BagsAsync(cs));

        await SeedArrivalAsync(cs, 1);
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bsm()));
        Assert.Equal(["1:live"], await BagsAsync(cs));
    }

    [Fact(DisplayName = "An offset of another airline or flight number changes nothing")]
    public async Task Other_flights_keep_the_nearest_date()
    {
        var cs = await DatabaseAsync(0, 1);
        await ConfigureAsync(cs, 1, airline: "LH");
        await ConfigureAsync(cs, 1, number: "101");

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bsm()));
        Assert.Equal(["0:live"], await BagsAsync(cs));
    }

    [Fact(DisplayName = "The offset is found without regard to case, and of two arrivals on that date the one from the origin is taken")]
    public async Task Origin_on_the_configured_date()
    {
        var cs = await DatabaseAsync();
        await SeedArrivalAsync(cs, 1, "LHR", "LHR");
        await SeedArrivalAsync(cs, 1, "JFK", "JFK");
        await ConfigureAsync(cs, 1, airline: "tk");

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bsm()));
        Assert.Equal(["JFK:live"], await BagsAsync(cs));
    }

    [Theory(DisplayName = "A message without a full date can only be placed with an offset of 0")]
    [InlineData(0, ApplyOutcome.Applied)]
    [InlineData(1, ApplyOutcome.Deferred)]
    public async Task Without_a_full_date(int days, ApplyOutcome expected)
    {
        var cs = await DatabaseAsync(0, 1);
        await ConfigureAsync(cs, days);

        Assert.Equal(expected, await ApplyAsync(cs, Message("BSM", 1, null)));
    }

    [Fact(DisplayName = "BSM CHG and BSM DEL of a configured flight act on the bag of the configured date")]
    public async Task Change_and_delete()
    {
        var cs = await DatabaseAsync(0, 1);
        await ConfigureAsync(cs, 1);
        await ApplyAsync(cs, Bsm());

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Chg()));
        Assert.Equal(["1:live"], await BagsAsync(cs));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Del()));
        Assert.Equal(["1:deleted"], await BagsAsync(cs));
    }

    [Fact(DisplayName = "BSM CHG moves a bag that was put on another date before the offset was configured")]
    public async Task Change_moves_a_misplaced_bag()
    {
        var cs = await DatabaseAsync(0, 1);
        await ApplyAsync(cs, Bsm());
        await ConfigureAsync(cs, 1);

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Chg()));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Chg())); // delivered again
        Assert.Equal(["0:deleted", "1:live"], await BagsAsync(cs));

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Del()));
        Assert.Equal(["0:deleted", "1:deleted"], await BagsAsync(cs));
    }

    [Fact(DisplayName = "BSM CHG leaves a misplaced bag as it is while the configured arrival is not in the BRS")]
    public async Task Change_waits_for_the_configured_arrival()
    {
        var cs = await DatabaseAsync(0);
        await ApplyAsync(cs, Bsm());
        await ConfigureAsync(cs, 1);

        Assert.Equal(ApplyOutcome.Deferred, await ApplyAsync(cs, Chg()));
        Assert.Equal(["0:live"], await BagsAsync(cs));
    }

    [Fact(DisplayName = "BSM CHG of a bag already unloaded from another date stays with that flight; no second bag is expected")]
    public async Task Change_after_unload()
    {
        var cs = await DatabaseAsync(0, 1);
        await ApplyAsync(cs, Bsm());
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            (await db.ArrivalBagSet.SingleAsync(Ct)).Unload(null, "agent");
            await db.SaveChangesAsync(Ct);
        }
        await ConfigureAsync(cs, 1);

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Chg()));
        Assert.Equal(["0:live"], await BagsAsync(cs));
    }

    [Theory(DisplayName = "BSM DEL removes a bag put on another date before the offset was configured, with or without the configured arrival")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delete_finds_a_misplaced_bag(bool configuredArrivalExists)
    {
        var cs = await DatabaseAsync(0);
        await ApplyAsync(cs, Bsm());
        if (configuredArrivalExists)
            await SeedArrivalAsync(cs, 1);
        await ConfigureAsync(cs, 1);

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Del()));
        Assert.Equal(["0:deleted"], await BagsAsync(cs));
    }

    [Theory(DisplayName = "The offset is -1 to +2; the flight number is given without the airline code")]
    [InlineData("TK", "100", -1, true)]
    [InlineData("TK", "100A", 2, true)]
    [InlineData("TK", "100", -2, false)]
    [InlineData("TK", "100", 3, false)]
    [InlineData("TK", "TK100", 1, false)]
    [InlineData("TK", "TK 100", 1, false)]
    [InlineData("", "100", 1, false)]
    public void Validation(string airline, string number, int days, bool valid) =>
        Assert.Equal(valid, new CreateArrivalDayOffsetRequestValidator().Validate(new CreateArrivalDayOffsetRequest(airline, number, days)).IsValid);
}
