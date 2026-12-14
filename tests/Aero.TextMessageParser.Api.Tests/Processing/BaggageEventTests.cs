using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

public class BaggageEventTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string _seat12A = ".S/Y/12A/C/001";
    private const string _seat14C = ".S/Y/14C/C/001";
    private const string _flightToLhr = ".F/LH400/12NOV/LHR/Y";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(DisplayName = "BSM, BSM CHG, BSM DEL and BUM: one event per message and bag, each with what its own message said")]
    public async Task Every_message_is_its_own_event()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BsmText(V, F, N1, P, _seat12A), T0);
        await SendAsync(db, ChgText(V, _flightToLhr, N1, P, _seat14C), T0.AddMinutes(5));
        await SendAsync(db, DelText(V, F, N1), T0.AddMinutes(10));
        await SendAsync(db, Build("BUM", null, NativeNewLine, V, F, N1), T0.AddMinutes(15));

        var events = await db.DepartureBaggageEvents.OrderBy(e => e.Id).ToListAsync(Ct);
        Check.SequenceEqual(["BSM", "BSMCHG", "BSMDEL", "BUM"], events.Select(e => e.MessageType), "Message types.");
        Check.True(events.All(e => e.Applied && !e.IsConsumed && e.TagNumber == "0220123456"), "Every event is there to be published.");
        Check.Equal("LHR", events[1].Destination, "The destination of the CHG.");
        Check.SequenceEqual(["12A", "14C"], events.Take(2).Select(e => e.ReadData().Passenger!.SeatNumber!), "Each its own seat.");
    }

    [Fact(DisplayName = "BPM: the event carries the processing data (.J .Q .U) of the message")]
    public async Task Bpm_carries_processing_data()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Build("BPM", null, NativeNewLine, V, ".J/R/50377/T4103/23JAN/183533L/T4C3", F,
            ".U/AVE1234BA//M/F/SIN/Y/QF6/24JAN/SYD", N1, ".Q/006"), T0);

        var data = (await db.DepartureBaggageEvents.SingleAsync(Ct)).ReadData();
        Check.True(data.Processing?.Info?.ScannerId == "T4103", "Scanner.");
        Check.Equal("AVE1234BA", data.Tag!.LoadUnit, "Load unit of the bag.");
    }

    [Fact(DisplayName = "No order check: an older message processed after a newer one is published too, in the order of processing; a duplicate is not")]
    public async Task Every_processed_message_is_published()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await SendAsync(db, ChgText(V, _flightToLhr, N1, P, _seat14C), T0.AddMinutes(10));
        await SendAsync(db, BsmText(V, F, N1, P, _seat12A), T0);          // older
        await SendAsync(db, BsmText(V, F, N1, P, _seat12A), T0);          // duplicate

        var rows = (await CapturingPublisher.PublishAllAsync(cs)).Departures;

        Check.SequenceEqual(["BSMCHG", "BSM"], rows.Select(r => r.MessageType), "Both, once each.");
        Check.True(rows.All(r => r.Applied), "Applied.");
        Check.SequenceEqual(["0220123456"], rows[0].BagTags, "One bag per message.");
        Check.Equal("14C", rows[0].Passenger?.SeatNumber, "Passenger detail comes from the event.");
        Check.Equal("LHR", rows[0].Destination, "Flight detail.");
    }
}
