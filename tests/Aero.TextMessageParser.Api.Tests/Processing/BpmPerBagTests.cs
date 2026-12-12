using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Extensions;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

/// <summary>A BPM says something different about each bag: its flight, load unit, status and screening.</summary>
public class BpmPerBagTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Bpm(params string[] body) => Build("BPM", null, NativeNewLine, body);

    private static string Sample(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "Rp1745", name + ".txt"));

    private static async Task<List<DepartureBaggageEvent>> EventsAsync(string raw)
    {
        await using var db = TestDbContextFactory.Create();
        await SendAsync(db, raw, T0);
        return await db.DepartureBaggageEvents.OrderBy(e => e.Id).ToListAsync(Ct);
    }

    private static DepartureBaggageEvent Of(List<DepartureBaggageEvent> events, string tag) => Assert.Single(events, e => e.TagNumber == tag);

    private static void Flight(DepartureBaggageEvent e, string airline, string number, string date, string? destination) =>
        Check.True(e.AirlineCode == airline && e.FlightNumber == number && e.FlightDate == date && e.Destination == destination,
            $"{e.TagNumber}: {e.AirlineCode}{e.FlightNumber}/{e.FlightDate}/{e.Destination}");

    [Fact(DisplayName = "Sample 21: each bag gets its own unit, sequence, status code and passenger; .J holds for both")]
    public async Task Sample_21()
    {
        var events = await EventsAsync(Sample("21_bpm_j_u_b_q_valid"));
        Check.Equal(2, events.Count, "Two bags.");

        var loaded = Of(events, "0125064717");
        var missed = Of(events, "0125068219");
        Flight(loaded, "BA", "111", "23JAN", "SIN");
        Flight(missed, "BA", "111", "23JAN", "SIN");

        var first = loaded.ReadData();
        Check.Equal("AVE1234BA", first.Tag!.LoadUnit, "Unit of the first bag.");
        Check.Equal("006", first.Tag.LoadSequence, "Sequence of the first bag.");
        Check.True(first.Tag.StatusCode is null, "No status code for the first bag.");
        Check.Equal("NORMAN", first.Passenger!.Name!.Trim().Split(' ')[^1], "Passenger of the first group.");
        Check.Equal("SBJ14X", first.PnrAddress, "PNR of the first group.");
        Check.Equal(0, first.Processing!.Irregularities.Count, "The .B is not the first bag's.");

        var second = missed.ReadData();
        Check.Equal("NAL", second.Tag!.StatusCode, "Status of the second bag.");
        Check.Equal("AVE1234BA", second.Tag.LoadUnit, "The unit in force when the .B came.");
        Check.True(second.Tag.LoadSequence is null, ".Q belongs to the first group.");
        Check.Equal("HAYDEN", second.Passenger!.Name!.Trim().Split(' ')[^1], "Passenger of the second group.");
        Check.True(second.PnrAddress is null, "The PNR belongs to the first group.");

        Check.True(first.Processing.Info!.AgentId == "50377" && second.Processing!.Info!.AgentId == "50377", ".J is message-wide.");
    }

    [Fact(DisplayName = "Sample 22: an offload names the flight and the status, no unit")]
    public async Task Sample_22()
    {
        var bag = Assert.Single(await EventsAsync(Sample("22_bpm_offload_valid")));
        Flight(bag, "BA", "296", "13JAN", "ORD");
        var tag = bag.ReadData().Tag!;
        Check.Equal("OFF", tag.StatusCode, "Status.");
        Check.True(tag.LoadUnit is null, "No unit.");
    }

    [Fact(DisplayName = "Sample 23: a container move stays one event without a bag, with every unit")]
    public async Task Sample_23()
    {
        var move = Assert.Single(await EventsAsync(Sample("23_bpm_container_move_valid")));
        Check.True(move.TagNumber is null, "No bag.");
        Flight(move, "UA", "259", "10JUL", "IAD");
        Check.SequenceEqual(["AKE6654UA", "AKE9898LH"], move.ReadData().Processing!.LoadUnits.Select(u => u.StowageDeviceId), "Both units.");
        Check.True(move.ReadData().Tag is null, "No per-bag block without a bag.");
    }

    [Fact(DisplayName = "Sample 24: the bags of two sectors get their own destination, unit and sequence")]
    public async Task Sample_24()
    {
        var events = await EventsAsync(Sample("24_bpm_multi_sector_valid"));
        Check.Equal(2, events.Count, "Two bags.");

        foreach (var (number, destination, sequence) in new[] { ("0081987654", "BKK", "006"), ("0081767676", "SIN", "026") })
        {
            var bag = Of(events, number);
            Flight(bag, "QF", "005", "21FEB", destination);
            var data = bag.ReadData();
            Check.Equal("AKE1234QF", data.Tag!.LoadUnit, "Unit.");
            Check.Equal(sequence, data.Tag.LoadSequence, "Sequence.");
            Check.Equal(destination, Assert.Single(data.Processing!.LoadUnits).Destination, "Only its own unit.");
        }
        Check.True(Of(events, "0081767676").ReadData().Passenger is null, "The .P is in the first group.");
    }

    [Fact(DisplayName = "Sample 25: a BPM without .F has no flight")]
    public async Task Sample_25()
    {
        var bag = Assert.Single(await EventsAsync(Sample("25_bpm_without_f_ground_tracking_valid")));
        Flight(bag, "", "", "", null);
        Check.True(bag.ReadData().Tag is { LoadUnit: null, StatusCode: null }, "An empty block: the bag was processed, nothing more.");
    }

    [Fact(DisplayName = "A BPM with two flights puts each bag on its own flight, with its own unit and passenger")]
    public async Task Two_flights_two_bags()
    {
        await using var db = TestDbContextFactory.Create();
        await SendAsync(db, Bpm(".V/1LLHR", ".F/BA111/23JAN/SIN", ".U/AKE11111BA", ".N/0125000001001", ".Q/001", ".P/1ONE/A",
            ".F/BA222/23JAN/HKG", ".N/0125000002001", ".P/1TWO/B"), T0);

        var bags = await db.ParsedDepartureBaggages.Include(b => b.Passenger).OrderBy(b => b.TagNumber).ToListAsync(Ct);
        Check.SequenceEqual(["111", "222"], bags.Select(b => b.FlightNumber), "Each bag on its own flight.");
        Check.True(bags[0].Passenger!.Name.Contains("ONE") && bags[1].Passenger!.Name.Contains("TWO"), "Each its own passenger.");
        Check.True(bags[0].ProcessingData!.Contains("AKE11111BA"), "Unit of the first flight.");
        Check.True(bags[1].ProcessingData is null, "A unit does not carry over to the next flight.");
    }

    [Fact(DisplayName = "Consecutive .N lines are one group: they share the unit and the sequence that follows")]
    public async Task Bags_of_one_group()
    {
        var events = await EventsAsync(Bpm(".V/1LLHR", ".F/BA111/23JAN/SIN", ".U/AKE11111BA", ".N/0125000001002", ".N/0125000009001",
            ".Q/004", ".U/AKE22222BA", ".N/0125000005001", ".Q/005"));

        Check.Equal(4, events.Count, "Four bags.");
        foreach (var tag in new[] { "0125000001", "0125000002", "0125000009" })
            Check.True(Of(events, tag).ReadData().Tag is { LoadUnit: "AKE11111BA", LoadSequence: "004" }, tag);
        Check.True(Of(events, "0125000005").ReadData().Tag is { LoadUnit: "AKE22222BA", LoadSequence: "005" }, "The second unit.");
    }

    [Fact(DisplayName = "A bag named twice for one flight is one event with both mentions")]
    public async Task Bag_named_twice()
    {
        var bag = Assert.Single(await EventsAsync(Bpm(".V/1LLHR", ".F/BA111/23JAN/SIN", ".U/AKE11111BA", ".N/0125000001001", ".Q/001",
            ".B/OFF/0125000001001")));
        Check.True(bag.ReadData().Tag is { LoadUnit: "AKE11111BA", LoadSequence: "001", StatusCode: "OFF" }, "Both mentions.");
    }

    [Fact(DisplayName = "A terminating BPM keeps the inbound flight written before the bags for every group")]
    public async Task Arrival_groups()
    {
        await using var db = TestDbContextFactory.Create();
        await SendAsync(db, Bpm(".V/1XFRA", ".I/LH100/11NOV/JFK", ".N/0125000001001", ".P/1ONE/A", ".N/0125000002001"), T0);

        var events = await db.ArrivalBaggageEvents.OrderBy(e => e.TagNumber).ToListAsync(Ct);
        Check.Equal(2, events.Count, "Both bags are on the arrival side.");
        Check.True(events.All(e => e.FlightNumber == "100" && e.ReadData().Tag is not null), "Both on the inbound flight.");
        Check.Equal(0, await db.DepartureBaggageEvents.CountAsync(Ct), "Nothing on the departure side.");
    }

    [Fact(DisplayName = "A BPM records data only: status and authorities of the bag stay as the BSM stated them")]
    public async Task Bpm_changes_no_status()
    {
        await using var db = TestDbContextFactory.Create();
        await SendAsync(db, BsmText(".V/1LLHR", ".F/BA111/23JAN/SIN", ".N/0125000001001", ".S/Y/12A/C/001///Y"), T0);
        await SendAsync(db, Bpm(".V/1LLHR", ".F/BA111/23JAN/SIN", ".B/OFF/0125000001001"), T0.AddMinutes(1));

        var bag = await db.ParsedDepartureBaggages.SingleAsync(Ct);
        Check.True(bag.Status == BaggageStatus.Active && bag.AuthorityToLoad == true && bag.AuthorityToTransport == true,
            $"{bag.Status} {bag.AuthorityToLoad} {bag.AuthorityToTransport}");
        var events = await db.DepartureBaggageEvents.OrderBy(e => e.Id).ToListAsync(Ct);
        Check.True(events[0].ReadData() is { Tag: null, Processing: null }, "A BSM event is as before.");
    }

    [Fact(DisplayName = "A raw message can be parsed without writing anything, good or bad")]
    public async Task Raw_parse_has_no_side_effects()
    {
        using var factory = new ApiFactory(removeProcessingService: true);
        using var scope = factory.Services.CreateScope();
        var parser = scope.ServiceProvider.GetRequiredService<RawMessageParser>();
        var db = scope.ServiceProvider.GetRequiredService<TextMessageParserDbContext>();
        static TextMessage Message(string raw)
        {
            var (header, footer) = raw.GetMessageIdentifier();
            return TextMessage.Create(raw, header, footer);
        }

        var good = parser.Parse(Message(Sample("24_bpm_multi_sector_valid")));
        var bad = parser.Parse(Message(Sample("30_bpm_bad_no_n_or_b")));

        Check.Equal(2, Assert.IsType<DepartureBagDto>(good.Value).Bags!.Count, "Grouped as in processing.");
        Check.True(!bad.IsSuccess && bad.Errors.Count == 1, "The error is returned.");
        Check.True(!db.ChangeTracker.Entries().Any(), "Nothing to save.");
        Check.Equal(0, await db.MessageErrors.CountAsync(Ct), "No error rows.");
    }
}

/// <summary>The same on a real PostgreSQL database (Docker): the unique indexes, the feeds and the acknowledgement.</summary>
[Trait("Kind", "Postgres")]
public class BpmFeedPostgresTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Bpm(params string[] body) => Build("BPM", null, NativeNewLine, body);

    [Fact(DisplayName = "Postgres: one BPM can name a bag on two flights: two bags, two events")]
    public async Task Same_tag_on_two_flights()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await SendAsync(db, Bpm(".V/1LLHR", ".F/BA111/23JAN/SIN", ".N/0125000001001", ".F/BA222/24JAN/SYD", ".N/0125000001001"), T0);
        await SendAsync(db, Bpm(".V/1XFRA", ".I/LH100/11NOV/JFK", ".N/0125000002001", ".P/1ONE/A", ".I/LH200/12NOV/BOS", ".N/0125000002001"),
            T0.AddMinutes(1));

        Check.Equal(2, await db.ParsedDepartureBaggages.CountAsync(Ct), "Departure bags.");
        Check.Equal(2, await db.DepartureBaggageEvents.CountAsync(Ct), "Departure events.");
        Check.Equal(2, await db.ParsedArrivalBaggages.CountAsync(Ct), "Arrival bags.");
        Check.Equal(2, await db.ArrivalBaggageEvents.CountAsync(Ct), "Arrival events.");
    }

    [Fact(DisplayName = "Postgres: .J and the per-bag data, screening included, reach the response of both feeds")]
    public async Task Processing_reaches_the_response()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using (var db = PostgresFixture.CreateContext(cs))
        {
            await SendAsync(db, Bpm(".V/1LLHR", ".J/R/50377/T4103/23JAN/183533L/T4C3", ".F/BA111/23JAN/SIN", ".U/AKE11111BA/FWD",
                ".N/0125000001001", ".Q/006", ".X/SEL/CLR/D/EDS/JS/OK", ".X//REJ", ".N/0125000002001"), T0);
            await SendAsync(db, Bpm(".V/1XFRA", ".I/LH100/11NOV/JFK", ".N/0125000003001", ".X/SEL/UCL"), T0.AddMinutes(1));
        }
        using var factory = new ApiFactory(removeProcessingService: true, cs);
        using var client = factory.CreateClient();

        var feed = await client.GetFromJsonAsync<List<ParsedMessageResponse>>("/api/parsedmessages", Ct);
        var screened = Assert.Single(feed!, e => e.BagTags[0] == "0125000001");
        Check.True(screened.Applied && screened.EventTimeUtc == T0, "Time and applied.");
        var p = screened.Processing!;
        Check.True(p is { AgentId: "50377", ScannerId: "T4103", ReadLocation: "T4C3", ProcessedDate: "23JAN", ProcessedTime: "183533L" }, p.ToString());
        Check.True(p.Tag is { LoadUnit: "AKE11111BA", Compartment: "FWD", LoadSequence: "006", StatusCode: null }, p.Tag!.ToString());
        Check.SequenceEqual(
            [new ParsedScreeningResponse("SEL", "CLR", "D", "EDS", "JS", "OK"), new ParsedScreeningResponse(null, "REJ", null, null, null, null)],
            p.Tag.Screening!, "Both .X of the first group.");
        Check.Equal(0, Assert.Single(feed!, e => e.BagTags[0] == "0125000002").Processing!.Tag!.Screening!.Count, ".X is per group.");

        var arrival = await client.GetFromJsonAsync<List<ArrivalBaggageEventResponse>>("/api/arrivalbaggageevents", Ct);
        var inbound = Assert.Single(arrival!);
        Check.True(inbound.Applied && inbound.Processing?.Tag?.Screening is [{ Result: "UCL" }], "Arrival screening.");
    }

    [Fact(DisplayName = "Postgres: a late BPM is delivered with Applied = false and counts for ConsumedAt; a late BSM does not")]
    public async Task Late_bpm_is_delivered()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        long bpm, arrivalBpm, lateBsm;
        await using (var db = PostgresFixture.CreateContext(cs))
        {
            await SendAsync(db, BsmText(".V/1LLHR", ".F/BA111/23JAN/SIN", ".N/0125000001001"), T0.AddHours(1));
            await SendAsync(db, BsmText(".V/1XFRA", ".I/LH100/11NOV/JFK", ".N/0125000002001"), T0.AddHours(1));
            bpm = (await ReceiveAsync(db, Bpm(".V/1LLHR", ".F/BA111/23JAN/SIN", ".B/NAL/0125000001001"), T0)).Id;
            arrivalBpm = (await ReceiveAsync(db, Bpm(".V/1XFRA", ".I/LH100/11NOV/JFK", ".N/0125000002001"), T0)).Id;
            lateBsm = (await ReceiveAsync(db, BsmText(".V/1LLHR", ".F/BA111/23JAN/SIN", ".N/0125000001001", ".P/1OLD/A"), T0)).Id;
            foreach (var id in new[] { bpm, arrivalBpm, lateBsm })
            {
                var message = await db.TextMessages.SingleAsync(m => m.Id == id, Ct);
                await db.TextMessages.Where(m => m.Id == id).ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, TextMessageStatus.Processing), Ct);
                await db.Entry(message).ReloadAsync(Ct);
                Check.True(await ProcessAsync(db, id), "Processed.");
                message.MarkProcessed(T0.AddHours(2));
                await db.SaveChangesAsync(Ct);
            }
        }
        using var factory = new ApiFactory(removeProcessingService: true, cs);
        using var client = factory.CreateClient();

        var feed = (await client.GetFromJsonAsync<List<ParsedMessageResponse>>("/api/parsedmessages", Ct))!;
        Check.True(Assert.Single(feed, e => e.TextMessageId == bpm) is { Applied: false, Processing.Tag.StatusCode: "NAL" }, "The late BPM.");
        Check.True(feed.All(e => e.TextMessageId != lateBsm), "A late BSM stays out of the feed.");
        var arrival = (await client.GetFromJsonAsync<List<ArrivalBaggageEventResponse>>("/api/arrivalbaggageevents", Ct))!;
        Check.True(Assert.Single(arrival, e => e.TextMessageId == arrivalBpm) is { Applied: false }, "The late arrival BPM.");

        await using var check = PostgresFixture.CreateContext(cs);
        Task<DateTime?> ConsumedAt(long id) => check.TextMessages.AsNoTracking().Where(m => m.Id == id).Select(m => m.ConsumedAt).SingleAsync(Ct);
        Check.True(await ConsumedAt(bpm) is null && await ConsumedAt(arrivalBpm) is null, "Not yet acknowledged.");

        await client.PostAsJsonAsync("/api/parsedmessages/consumed", new { ids = feed.Select(e => e.Id).ToArray() }, Ct);
        await client.PostAsJsonAsync("/api/arrivalbaggageevents/consumed", new { ids = arrival.Select(e => e.Id).ToArray() }, Ct);
        Check.True(await ConsumedAt(bpm) is not null && await ConsumedAt(arrivalBpm) is not null, "Both completed.");
    }
}
