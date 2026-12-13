using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Tests.TextMessageParser;

/// <summary>Which passenger of a flight a BSM belongs to, on departure and arrival (PostgreSQL, Docker).</summary>
[Trait("Kind", "Postgres")]
public class PassengerMatchingTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private const string _name = "DOE/JOHN";
    private const string _tagA = "0220000001";
    private const string _tagB = "0220000002";
    private const string _tagC = "0220000003";
    private static readonly DateTime _t0 = new(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly _day = new(2026, 11, 12);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Passenger(string Name, string? Sequence, string? Security);

    public enum Side { Departure, Arrival }

    private async Task<string> SeedAsync()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        db.DepartureFlightSet.Add(DepartureFlight.Create("D1", "LH", "400", "JFK", "JFK", _t0.AddHours(6), _day, null));
        db.ArrivalFlightSet.Add(ArrivalFlight.Create("A1", "LH", "400", "FRA", "FRA", _t0.AddHours(1), _day, null));
        await db.SaveChangesAsync(Ct);
        return cs;
    }

    private static async Task BsmAsync(string cs, Side side, long id, string tag, string? sequence = null, string? security = null,
        string type = "BSM", string name = _name, string[]? moreTags = null)
    {
        var passenger = new ParsedPassengerResponse('C', name, sequence, security, 'Y', null, null);
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var applier = ScannerPostgresFixture.Applier(db);
        var outcome = side == Side.Departure
            ? await applier.ApplyBagEventAsync(new ParsedMessageResponse(id, id, type, null, 'L', "FRA", "LH", "400", "12NOV", "JFK",
                true, true, null, [tag, .. moreTags ?? []], [], passenger, null, _t0, FlightDay: _day), Ct)
            : await applier.ApplyArrivalBagEventAsync(new ArrivalBaggageEventResponse(id, id, type, _t0, null, 'X', "FRA", "LH", "400",
                "12NOV", "FRA", 'Y', tag, null, [], passenger, null, _t0, _day), Ct);
        Assert.Equal(Application.TextMessages.ApplyOutcome.Applied, outcome);
    }

    // The passengers in the order they were created, and for every tag the position of its passenger in that list.
    private static async Task<(List<Passenger> Passengers, Dictionary<string, int> Owners)> ReadAsync(string cs, Side side)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var rows = side == Side.Departure
            ? await db.DepartureFlightPassengerSet.OrderBy(p => p.Id)
                .Select(p => new { p.Id, p.PassengerName, p.SequenceNumber, p.SecurityNumber }).ToListAsync(Ct)
            : await db.ArrivalFlightPassengerSet.OrderBy(p => p.Id)
                .Select(p => new { p.Id, p.PassengerName, p.SequenceNumber, p.SecurityNumber }).ToListAsync(Ct);
        var tags = side == Side.Departure
            ? await db.DepartureBagSet.Select(b => new { b.TagNumber, b.FlightPassengerId }).ToListAsync(Ct)
            : await db.ArrivalBagSet.Select(b => new { b.TagNumber, b.FlightPassengerId }).ToListAsync(Ct);
        return ([.. rows.Select(r => new Passenger(r.PassengerName, r.SequenceNumber, r.SecurityNumber))],
            tags.ToDictionary(t => t.TagNumber, t => rows.FindIndex(r => r.Id == t.FlightPassengerId)));
    }

    [Theory(DisplayName = "Passengers of one name with different numbers stay two passengers")]
    [InlineData(Side.Departure, "001", "101", "002", "102")]
    [InlineData(Side.Departure, "001", null, "002", null)]
    [InlineData(Side.Departure, null, "101", null, "102")]
    [InlineData(Side.Arrival, "001", "101", "002", "102")]
    [InlineData(Side.Arrival, "001", null, "002", null)]
    [InlineData(Side.Arrival, null, "101", null, "102")]
    public async Task Different_numbers(Side side, string? sequenceA, string? securityA, string? sequenceB, string? securityB)
    {
        var cs = await SeedAsync();
        await BsmAsync(cs, side, 1, _tagA, sequenceA, securityA);
        await BsmAsync(cs, side, 2, _tagB, sequenceB, securityB);

        var (passengers, owners) = await ReadAsync(cs, side);
        Assert.Equal([new(_name, sequenceA, securityA), new(_name, sequenceB, securityB)], passengers);
        Assert.Equal((0, 1), (owners[_tagA], owners[_tagB]));
    }

    [Theory(DisplayName = "Numbers that arrive after a message with the name only are taken by the same passenger; a repeat creates nothing")]
    [InlineData(Side.Departure)]
    [InlineData(Side.Arrival)]
    public async Task Numbers_after_the_name(Side side)
    {
        var cs = await SeedAsync();
        await BsmAsync(cs, side, 1, _tagA);
        await BsmAsync(cs, side, 2, _tagB, "001", "101");
        await BsmAsync(cs, side, 2, _tagB, "001", "101");
        await BsmAsync(cs, side, 3, _tagC);

        var (passengers, owners) = await ReadAsync(cs, side);
        Assert.Equal([new(_name, "001", "101")], passengers);
        Assert.Equal((0, 0, 0), (owners[_tagA], owners[_tagB], owners[_tagC]));
    }

    [Theory(DisplayName = "With two passengers of the name, a message without numbers goes to the one that has the tag, else to a new one")]
    [InlineData(Side.Departure)]
    [InlineData(Side.Arrival)]
    public async Task Two_of_the_name(Side side)
    {
        var cs = await SeedAsync();
        await BsmAsync(cs, side, 1, _tagA, "001");
        await BsmAsync(cs, side, 2, _tagB, "002");
        await BsmAsync(cs, side, 3, _tagB);
        await BsmAsync(cs, side, 4, _tagC);
        await BsmAsync(cs, side, 4, _tagC);

        var (passengers, owners) = await ReadAsync(cs, side);
        Assert.Equal([new(_name, "001", null), new(_name, "002", null), new(_name, null, null)], passengers);
        Assert.Equal((0, 1, 2), (owners[_tagA], owners[_tagB], owners[_tagC]));
    }

    [Theory(DisplayName = "A number is not overwritten: another number for a known tag is another passenger and the bag stays where it is")]
    [InlineData(Side.Departure)]
    [InlineData(Side.Arrival)]
    public async Task Another_number_for_a_known_tag(Side side)
    {
        var cs = await SeedAsync();
        await BsmAsync(cs, side, 1, _tagA, "001", "101");
        await BsmAsync(cs, side, 2, _tagA, "001", "999"); // found by the sequence number
        await BsmAsync(cs, side, 3, _tagA, "002");       // no number of the first passenger
        await BsmAsync(cs, side, 3, _tagA, "002");

        var (passengers, owners) = await ReadAsync(cs, side);
        Assert.Equal([new(_name, "001", "101"), new(_name, "002", null)], passengers);
        Assert.Equal(0, owners[_tagA]);
    }

    // BSM CHG as a correction: the tag already belongs to a passenger of this name.

    [Theory(DisplayName = "A change with another number for a known tag corrects the number of its passenger")]
    [InlineData(Side.Departure, "001", "101", "002", "102")]
    [InlineData(Side.Departure, "001", "101", "001", "999")] // found by the sequence number, the security number differs
    [InlineData(Side.Departure, "001", null, "002", null)]
    [InlineData(Side.Departure, null, "101", null, "102")]
    [InlineData(Side.Arrival, "001", "101", "002", "102")]
    [InlineData(Side.Arrival, "001", "101", "001", "999")]
    [InlineData(Side.Arrival, "001", null, "002", null)]
    [InlineData(Side.Arrival, null, "101", null, "102")]
    public async Task Correction(Side side, string? sequenceA, string? securityA, string? sequenceB, string? securityB)
    {
        var cs = await SeedAsync();
        await BsmAsync(cs, side, 1, _tagA, sequenceA, securityA);
        await BsmAsync(cs, side, 2, _tagA, sequenceB, securityB, type: "BSMCHG");
        await BsmAsync(cs, side, 2, _tagA, sequenceB, securityB, type: "BSMCHG");

        var (passengers, owners) = await ReadAsync(cs, side);
        Assert.Equal([new(_name, sequenceB, securityB)], passengers);
        Assert.Equal(0, owners[_tagA]);
    }

    [Theory(DisplayName = "A correction keeps the number the change does not carry")]
    [InlineData(Side.Departure)]
    [InlineData(Side.Arrival)]
    public async Task Partial_correction(Side side)
    {
        var cs = await SeedAsync();
        await BsmAsync(cs, side, 1, _tagA, "001", "101");
        await BsmAsync(cs, side, 2, _tagA, "002", type: "BSMCHG");

        var (passengers, _) = await ReadAsync(cs, side);
        Assert.Equal([new(_name, "002", "101")], passengers);
    }

    [Theory(DisplayName = "A change with a number another passenger holds corrects nothing and merges nobody")]
    [InlineData(Side.Departure, "002", null)]
    [InlineData(Side.Departure, "003", "102")]
    [InlineData(Side.Arrival, "002", null)]
    [InlineData(Side.Arrival, "003", "102")]
    public async Task Number_of_another(Side side, string? sequence, string? security)
    {
        var cs = await SeedAsync();
        await BsmAsync(cs, side, 1, _tagA, "001", "101");
        await BsmAsync(cs, side, 2, _tagB, "002", "102");
        await BsmAsync(cs, side, 3, _tagA, sequence, security, type: "BSMCHG");

        var (passengers, owners) = await ReadAsync(cs, side);
        Assert.Equal([new(_name, "001", "101"), new(_name, "002", "102")], passengers);
        Assert.Equal((0, 1), (owners[_tagA], owners[_tagB]));
    }

    [Theory(DisplayName = "A change under another name corrects nothing")]
    [InlineData(Side.Departure)]
    [InlineData(Side.Arrival)]
    public async Task Another_name(Side side)
    {
        var cs = await SeedAsync();
        await BsmAsync(cs, side, 1, _tagA, "001", "101");
        await BsmAsync(cs, side, 2, _tagA, "002", type: "BSMCHG", name: "ROE/JANE");

        var (passengers, owners) = await ReadAsync(cs, side);
        Assert.Equal([new(_name, "001", "101"), new("ROE/JANE", "002", null)], passengers);
        Assert.Equal(0, owners[_tagA]);
    }

    [Fact(DisplayName = "A change listing the bags of two passengers of the name corrects neither")]
    public async Task Tags_of_two_passengers()
    {
        var cs = await SeedAsync();
        await BsmAsync(cs, Side.Departure, 1, _tagA, "001");
        await BsmAsync(cs, Side.Departure, 2, _tagB, "002");
        await BsmAsync(cs, Side.Departure, 3, _tagA, "003", type: "BSMCHG", moreTags: [_tagB]);

        var (passengers, owners) = await ReadAsync(cs, Side.Departure);
        Assert.Equal([new(_name, "001", null), new(_name, "002", null), new(_name, "003", null)], passengers);
        Assert.Equal((0, 1), (owners[_tagA], owners[_tagB]));
    }
}
