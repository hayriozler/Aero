extern alias MigrationsProject;

using Aero.Scanner.Application.Flights;
using Aero.Scanner.Application.TextMessages;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.HandlingContracts;
using Aero.Scanner.Domain.Aggregates.Mappings;
using Aero.Scanner.Domain.Enums;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using FlightNumberRepair = MigrationsProject::Aero.Scanner.Migrations.FlightNumberRepair;

namespace Aero.Scanner.Tests.TextMessageParser;

/// <summary>Flight numbers written differently by flight systems and messages (PostgreSQL, Docker).</summary>
[Trait("Kind", "Postgres")]
public class FlightNumberTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private const string _tag = "0220123456";
    private static readonly DateTime _t0 = new(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly _day = new(2026, 11, 12);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory(DisplayName = "A flight number has one form, whoever writes it")]
    [InlineData("TK", "TK 100", "100")]
    [InlineData("TK", "TK100", "100")]
    [InlineData("TK", "0100", "100")]
    [InlineData("TK", "100", "100")]
    [InlineData("TK", "TK 7", "007")]
    [InlineData("TK", "0007", "007")]
    [InlineData("TK", "TK 1234", "1234")]
    [InlineData("TK", "tk 0100a", "100A")]
    [InlineData("TK", "THY 100", "100")]
    [InlineData("TK", "THY12345", "12345")]
    [InlineData("9W", "9W123", "123")]
    [InlineData("9W", "9W 123", "123")]
    [InlineData("TK", "6E12", "012")]
    [InlineData("W6", "W61234", "1234")]
    [InlineData("TK", "TCABC", "TCABC")]
    public void Canonical(string airline, string written, string expected)
    {
        Assert.Equal(expected, FlightNumbers.Canonical(airline, written));
        Assert.Equal(expected, FlightNumbers.Canonical(airline, expected));
    }

    private static SyncedFlight Synced(string direction, string id, string number) =>
        new(direction, id, "TK", number, _t0.AddHours(6), null, "JFK", null, null, null, null, null);

    private static async Task SyncAsync(string cs, params SyncedFlight[] flights)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        await new FlightSyncService(db, new UtcStation(), ScannerPostgresFixture.Inbox(db)).ApplyAsync(flights, Ct);
    }

    private static ParsedMessageResponse Bag(string type, long id, string number) =>
        new(id, id, type, null, 'L', "FRA", "TK", number, "12NOV", "JFK", true, true, null, [_tag], [],
            type == "BSM" ? new ParsedPassengerResponse('C', "DOE/JOHN", "001", "123", 'Y', null, "12A") : null, null, _t0, FlightDay: _day);

    private static FlightEventResponse FlightMessage(string type, long id, DateTime at, string number) =>
        new(id, id, type, at, null, 'L', "TK", number, "12NOV", "FRA", "JFK", "JFK", "JFK", ["JFK"], at, _day);

    private static async Task<ApplyOutcome> ApplyAsync(string cs, ParsedMessageResponse e)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await new ParsedMessageApplier(db, NullLogger<ParsedMessageApplier>.Instance).ApplyBagEventAsync(e, Ct);
    }

    private static async Task<ApplyOutcome> ApplyAsync(string cs, FlightEventResponse e)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        return await new ParsedMessageApplier(db, NullLogger<ParsedMessageApplier>.Instance).ApplyFlightEventAsync(e, Ct);
    }

    [Fact(DisplayName = "BSM, BUM, BSM DEL, FOM and FCM find a flight whatever leading zeros either side uses")]
    public async Task Departure_messages()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SyncAsync(cs, Synced("Departure", "1", "TK 7"));

        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bag("BSM", 1, "0007")));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bag("BUM", 2, "7")));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bag("BSMDEL", 3, "007")));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, FlightMessage("FOM", 4, _t0, "07")));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, FlightMessage("FCM", 5, _t0.AddHours(1), "0007")));

        await using var db = ScannerPostgresFixture.CreateContext(cs);
        Assert.Equal("CLOSED", (await db.DepartureFlightSet.SingleAsync(Ct)).BaggageState);
    }

    [Fact(DisplayName = "A number with an operational suffix is another flight than the number without it")]
    public async Task Suffix()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SyncAsync(cs, Synced("Departure", "1", "TK 100"));
        Assert.Equal(ApplyOutcome.Deferred, await ApplyAsync(cs, Bag("BSM", 1, "100A")));

        await SyncAsync(cs, Synced("Departure", "2", "0100A"));
        Assert.Equal(ApplyOutcome.Applied, await ApplyAsync(cs, Bag("BSM", 1, "100A")));
    }

    [Theory(DisplayName = "The arrival day offset applies whatever form the number was entered and sent in")]
    [InlineData("0100", "100")]
    [InlineData("100", "0100")]
    public async Task Arrival_offset(string entered, string sent)
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await SyncAsync(cs, Synced("Arrival", "1", "TK 100"));
        await using (var seed = ScannerPostgresFixture.CreateContext(cs))
        {
            seed.ArrivalDayOffsetSet.Add(ArrivalDayOffset.Create("TK", entered, 1));
            await seed.SaveChangesAsync(Ct);
        }

        var message = new ArrivalBaggageEventResponse(1, 1, "BSM", _t0, null, 'X', "IST", "TK", sent, "12NOV", "JFK", 'Y', _tag, null, [],
            new ParsedPassengerResponse('C', "DOE/JOHN", "001", "123", 'Y', null, "12A"), null, _t0, _day);
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var applier = new ParsedMessageApplier(db, NullLogger<ParsedMessageApplier>.Instance);
        // The only arrival lands on the departure date, not the day after.
        Assert.Equal(ApplyOutcome.Deferred, await applier.ApplyArrivalBagEventAsync(message, Ct));
        Assert.Equal(ApplyOutcome.Applied, await applier.ApplyArrivalBagEventAsync(message with { FlightDay = _day.AddDays(-1) }, Ct));
    }

    // Rows as the earlier versions wrote them: around SetFlightData, which would correct the number.
    private static async Task StoreAsync(string cs, params (string Id, string Number)[] rows)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        foreach (var (id, number) in rows)
        {
            var departure = DepartureFlight.Create("D" + id, "TK", "1", "JFK", "JFK", _t0.AddHours(6), _day, null);
            db.DepartureFlightSet.Add(departure);
            db.Entry(departure).Property(f => f.FlightNumber).CurrentValue = number;
            var arrival = ArrivalFlight.Create("A" + id, "TK", "1", "JFK", "JFK", _t0.AddHours(6), _day, null);
            db.ArrivalFlightSet.Add(arrival);
            db.Entry(arrival).Property(f => f.FlightNumber).CurrentValue = number;
        }
        await db.SaveChangesAsync(Ct);
    }

    private static async Task<List<string>> NumbersAsync(string cs)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var departures = await db.DepartureFlightSet.OrderBy(f => f.RemoteSystemId).Select(f => f.RemoteSystemId + "=" + f.FlightNumber).ToListAsync(Ct);
        var arrivals = await db.ArrivalFlightSet.OrderBy(f => f.RemoteSystemId).Select(f => f.RemoteSystemId + "=" + f.FlightNumber).ToListAsync(Ct);
        return [.. departures, .. arrivals];
    }

    [Fact(DisplayName = "When the flight system sends cut flights again, each gets its own number back, also the two that looked the same")]
    public async Task Reload_corrects_cut_rows()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await StoreAsync(cs, ("1", "TK 10"), ("2", "TK 10"));

        await SyncAsync(cs, Synced("Departure", "D1", "TK 100"), Synced("Departure", "D2", "TK 101"),
            Synced("Arrival", "A1", "TK 100"), Synced("Arrival", "A2", "TK 101"));

        Assert.Equal(["D1=100", "D2=101", "A1=100", "A2=101"], await NumbersAsync(cs));
    }

    [Fact(DisplayName = "The repair corrects stored numbers that are complete and leaves those that may have been cut")]
    public async Task Repair()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await StoreAsync(cs, ("1", "TK 7"), ("2", "0100"), ("3", "TK 10"), ("4", "100"), ("5", "TCABC"));

        for (var run = 0; run < 2; run++)
        {
            await using var db = ScannerPostgresFixture.CreateContext(cs);
            var result = await new FlightNumberRepair(db).RunAsync(Ct);
            // Left alone and counted: "TK 10", as a departure and as an arrival.
            Assert.Equal((run == 0 ? 4 : 0, 2), result);
        }

        Assert.Equal(["D1=007", "D2=100", "D3=TK 10", "D4=100", "D5=TCABC", "A1=007", "A2=100", "A3=TK 10", "A4=100", "A5=TCABC"],
            await NumbersAsync(cs));
    }

    [Fact(DisplayName = "A handling contract for flight numbers entered with the airline code covers those flights")]
    public async Task Handling_contract()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using (var seed = ScannerPostgresFixture.CreateContext(cs))
        {
            seed.CompanySet.Add(Company.Create("HVS", "Havas", CompanyType.HandlingAgent));
            var contract = AirlineHandlingContract.Create("TK", "HVS", _t0.AddDays(-1), _t0.AddDays(1));
            contract.SetFlightNumbers(["TK001"]);
            seed.HandlingContractSet.Add(contract);
            await seed.SaveChangesAsync(Ct);
        }

        await SyncAsync(cs, Synced("Departure", "1", "TK 1"));

        await using var db = ScannerPostgresFixture.CreateContext(cs);
        Assert.Equal("HVS", (await db.DepartureFlightSet.SingleAsync(Ct)).HandlingCompanyCode);
    }

    private sealed class UtcStation : ITenantTimeZone
    {
        public DateOnly LocalDate(DateTime utc) => DateOnly.FromDateTime(utc);
    }
}
