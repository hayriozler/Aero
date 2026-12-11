using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

public class BaggageStateTests
{
    private const string _seat12A = ".S/Y/12A/C/001";
    private const string _seat14C = ".S/Y/14C/C/001";
    private const string _flightToLhr = ".F/LH400/12NOV/LHR/Y";

    private static Task<ParsedDepartureBaggage> OnlyBagAsync(Aero.TextMessageParser.Infrastructure.Persistence.TextMessageParserDbContext db) =>
        db.ParsedDepartureBaggages.Include(b => b.Passenger).Include(b => b.Onwards).SingleAsync(TestContext.Current.CancellationToken);

    [Fact(DisplayName = "BSM CHG: updates the bag (destination) and the passenger (seat) instead of adding a row")]
    public async Task Chg_updates_the_bag()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BsmText(V, F, N1, P, _seat12A), T0);
        await SendAsync(db, ChgText(V, _flightToLhr, N1, P, _seat14C), T0.AddMinutes(5));

        var bag = await OnlyBagAsync(db);
        Check.Equal("LHR", bag.Destination, "Destination follows the CHG.");
        Check.Equal("14C", bag.Passenger!.SeatNumber, "Seat follows the CHG.");
        Check.Equal(BaggageStatus.Active, bag.Status, "Still active.");
        Check.Equal(1, await db.ParsedPassengers.CountAsync(TestContext.Current.CancellationToken), "The passenger is updated, not added.");
        Check.Equal(2, await db.DepartureBaggageEvents.CountAsync(TestContext.Current.CancellationToken), "Both messages are in the history.");
    }

    [Fact(DisplayName = "BSM DEL: marks the bag deleted and keeps the row and its history")]
    public async Task Del_marks_the_bag_deleted()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BsmText(V, F, N1, P), T0);
        await SendAsync(db, DelText(V, F, N1), T0.AddMinutes(5));

        var bag = await OnlyBagAsync(db);
        Check.Equal(BaggageStatus.Deleted, bag.Status, "Deleted.");
        Check.True(bag.StatusChangedAtUtc == T0.AddMinutes(5), "Status time is the message time.");
        Check.Equal(2, await db.DepartureBaggageEvents.CountAsync(TestContext.Current.CancellationToken), "History keeps both.");
    }

    [Fact(DisplayName = "BUM: marks the bag unloaded")]
    public async Task Bum_marks_the_bag_unloaded()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BsmText(V, F, N1, P), T0);
        await SendAsync(db, Build("BUM", null, NativeNewLine, V, F, N1), T0.AddMinutes(5));

        Check.Equal(BaggageStatus.Unloaded, (await OnlyBagAsync(db)).Status, "Unloaded.");
    }

    [Fact(DisplayName = "A BSM newer than a BSM DEL makes the bag active again")]
    public async Task Newer_bsm_after_del_reactivates()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BsmText(V, F, N1, P), T0);
        await SendAsync(db, DelText(V, F, N1), T0.AddMinutes(5));
        await SendAsync(db, BsmText(V, F, N1, P, _seat14C), T0.AddMinutes(10));

        var bag = await OnlyBagAsync(db);
        Check.Equal(BaggageStatus.Active, bag.Status, "Active again.");
        Check.Equal("14C", bag.Passenger!.SeatNumber, "New data applied.");
    }

    [Fact(DisplayName = "Out of order: an older BSM cannot overwrite a newer BSM CHG; it stays in the history as not applied")]
    public async Task Older_bsm_does_not_overwrite_newer_chg()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, ChgText(V, _flightToLhr, N1, P, _seat14C), T0.AddMinutes(10));
        await SendAsync(db, BsmText(V, F, N1, P, _seat12A), T0);

        var bag = await OnlyBagAsync(db);
        Check.Equal("LHR", bag.Destination, "Destination of the newer CHG stays.");
        Check.Equal("14C", bag.Passenger!.SeatNumber, "Seat of the newer CHG stays.");
        var events = await db.DepartureBaggageEvents.OrderBy(e => e.Id).ToListAsync(TestContext.Current.CancellationToken);
        Check.SequenceEqual([true, false], events.Select(e => e.Applied), "The older message is history only.");
        Check.True(bag.LastMessageAtUtc == T0.AddMinutes(10), "The bag keeps the newest message time.");
    }

    [Fact(DisplayName = "Out of order: an older BSM cannot bring back a deleted bag")]
    public async Task Older_bsm_does_not_undo_del()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, DelText(V, F, N1), T0.AddMinutes(10));
        await SendAsync(db, BsmText(V, F, N1, P), T0);

        Check.Equal(BaggageStatus.Deleted, (await OnlyBagAsync(db)).Status, "The tombstone wins.");
    }

    [Fact(DisplayName = "Out of order: same message time, the .V part number decides")]
    public async Task Part_number_orders_messages_with_the_same_time()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, ChgText(".V/7LFRA/2", _flightToLhr, N1, P), T0);
        await SendAsync(db, BsmText(".V/7LFRA/1", F, N1, P), T0);

        var bag = await OnlyBagAsync(db);
        Check.Equal("LHR", bag.Destination, "Part 2 is newer than part 1.");
        Check.Equal(2, bag.LastPartNumber, "Part number is remembered.");
    }

    [Fact(DisplayName = "BPM: adds the processing data (.J .Q .U) to the bag and keeps its status")]
    public async Task Bpm_adds_processing_data()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BsmText(V, F, N1, P), T0);
        await SendAsync(db, Build("BPM", null, NativeNewLine, V, ".J/R/50377/T4103/23JAN/183533L/T4C3", F,
            ".U/AVE1234BA//M/F/SIN/Y/QF6/24JAN/SYD", N1, ".Q/006"), T0.AddMinutes(5));

        var bag = await OnlyBagAsync(db);
        Check.True(bag.ProcessingData is not null && bag.ProcessingData.Contains("T4103") && bag.ProcessingData.Contains("AVE1234BA"),
            "The scanner and the load unit of the BPM are on the bag.");
        Check.Equal(BaggageStatus.Active, bag.Status, "A BPM does not change the status.");
        Check.Equal("JOHN DOE", bag.Passenger!.Name, "The BSM data stays.");
        Check.Equal(2, await db.DepartureBaggageEvents.CountAsync(TestContext.Current.CancellationToken), "Both are in the history.");
    }

    [Fact(DisplayName = "Bags link to passengers: one passenger, many bags")]
    public async Task One_passenger_many_bags()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BsmText(V, F, ".N/0220123456002", P, _seat12A), T0);
        await SendAsync(db, BsmText(V, F, N3, P, _seat12A), T0.AddMinutes(1));

        var bags = await db.ParsedDepartureBaggages.ToListAsync(TestContext.Current.CancellationToken);
        Check.Equal(3, bags.Count, "Two tags of .N plus the second message.");
        Check.Equal(1, bags.Select(b => b.PassengerId).Distinct().Count(), "All bags point to the same passenger.");
        Check.Equal(1, await db.ParsedPassengers.CountAsync(TestContext.Current.CancellationToken), "One passenger row.");
    }

    [Fact(DisplayName = "Passenger key: the PNR (.L) is the key when present, otherwise name + flight; a family under one PNR is not merged")]
    public async Task Passenger_key_uses_pnr_then_name()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BsmText(V, F, N1, P, ".L/ABC123"), T0);
        await SendAsync(db, BsmText(V, F, N2, ".P/DOE/JANE", ".L/ABC123"), T0.AddMinutes(2));
        await SendAsync(db, BsmText(V, F, N3, ".P/ROE/RICK"), T0.AddMinutes(3));

        var passengers = await db.ParsedPassengers.OrderBy(p => p.Id).ToListAsync(TestContext.Current.CancellationToken);
        Check.Equal(3, passengers.Count, "JOHN and JANE share a PNR but are two passengers, RICK has no PNR.");
        Check.SequenceEqual(["ABC123", "ABC123", null], passengers.Select(p => p.PnrAddress), "PNR kept on the passenger.");
        Check.True(passengers[2].PassengerKey.StartsWith("N|", StringComparison.Ordinal), "No PNR: name + flight key.");
        Check.True(passengers[0].PassengerKey.StartsWith("P|ABC123|", StringComparison.Ordinal), "PNR key.");
    }

    [Fact(DisplayName = "Feed: GET /api/parsedmessages returns applied, unconsumed events with the old response shape; stale events and duplicates are not in it")]
    public async Task Feed_serves_applied_events()
    {
        using var factory = new ApiFactory(removeProcessingService: true);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Aero.TextMessageParser.Infrastructure.Persistence.TextMessageParserDbContext>();
        await SendAsync(db, ChgText(V, _flightToLhr, N1, P, _seat14C), T0.AddMinutes(10));
        await SendAsync(db, BsmText(V, F, N1, P, _seat12A), T0);          // stale
        await SendAsync(db, BsmText(V, F, N1, P, _seat12A), T0);          // duplicate
        using var client = factory.CreateClient();

        var rows = await client.GetFromJsonAsync<List<Aero.TextMessageParser.Contracts.Responses.ParsedMessageResponse>>("/api/parsedmessages", TestContext.Current.CancellationToken);

        Check.Equal(1, rows!.Count, "Only the applied CHG is in the feed.");
        Check.Equal("BSMCHG", rows[0].MessageType, "Message type.");
        Check.SequenceEqual(["0220123456"], rows[0].BagTags, "One bag per entry.");
        Check.Equal("14C", rows[0].Passenger?.SeatNumber, "Passenger detail comes from the event.");
        Check.Equal("LHR", rows[0].Destination, "Flight detail.");

    }
}
