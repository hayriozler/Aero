using System.Text;
using System.Text.Json;
using Aero.Scanner.DataExchange.AeroFlightSource;
using Aero.Shared.Messaging.Infrastructure.RabbitMq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aero.Scanner.Tests;

public class FlightDatasetTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 26, 8, 0, 0, TimeSpan.Zero);

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeClient(Func<string, FlightDatasetResult> answer) : IFlightDatasetClient
    {
        public List<(string Tenant, string Direction, DateOnly Start, DateOnly End)> Requests { get; } = [];

        public Task<FlightDatasetResult> RequestFlightsAsync(string tenantId, string direction, DateOnly start, DateOnly end, CancellationToken ct)
        {
            Requests.Add((tenantId, direction, start, end));
            return Task.FromResult(answer(direction));
        }
    }

    private static FlightDatasetRow Arrival(long id) => new(
        id, null, "TK", "100", null, null, "LND", null, new DateTimeOffset(2026, 12, 26, 9, 0, 0, TimeSpan.Zero), null, null, null,
        "TC-ABC", "LHR", null, "T1", null, "B1", null, "P3", null, "I", null, "TK", null, "AMS", null);

    private static FlightDatasetRow Departure(long id) => new(
        null, id, null, null, "TK", "101", null, "SKD", null, null, new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero), null,
        null, null, "JFK", null, "T2", null, null, null, "P4", null, "I", null, "TK", null, "ESB");

    private static AeroFlightLoader Loader(IFlightDatasetClient client) => new(client, new Clock(_now), NullLogger<AeroFlightLoader>.Instance);

    [Fact]
    public async Task The_loader_sends_one_request_per_direction_for_a_window_within_the_maximum()
    {
        var client = new FakeClient(d => FlightDatasetResult.Completed(d == "A" ? [Arrival(1)] : [Departure(2)], "UTC"));

        var load = await Loader(client).LoadAsync("AYT", CancellationToken.None);

        Assert.Equal(["A", "D"], client.Requests.Select(r => r.Direction));
        Assert.All(client.Requests, r =>
        {
            Assert.Equal("AYT", r.Tenant);
            Assert.Equal(new DateOnly(2026, 12, 25), r.Start);
            Assert.Equal(new DateOnly(2026, 12, 27), r.End);
            Assert.InRange(r.End.DayNumber - r.Start.DayNumber, 0, 3);
        });
        Assert.Equal(_now, load.RequestedAt);
        Assert.Equal(2, load.Flights!.Count);
    }

    [Fact]
    public async Task The_rows_become_flights_of_their_direction()
    {
        var client = new FakeClient(d => FlightDatasetResult.Completed(d == "A" ? [Arrival(1)] : [Departure(2)], "UTC"));

        var flights = (await Loader(client).LoadAsync("AYT", CancellationToken.None)).Flights!;

        var arrival = Assert.Single(flights, f => f.Direction == "Arrival");
        Assert.Equal(("1", "TK", "100", "LHR", "AMS", "B1", "P3"),
            (arrival.RemoteId, arrival.AirlineCode, arrival.FlightNumber, arrival.OtherAirport, arrival.StopAirport, arrival.Belts, arrival.ParkPosition));
        var departure = Assert.Single(flights, f => f.Direction == "Departure");
        Assert.Equal(("2", "JFK", "ESB", string.Empty), (departure.RemoteId, departure.OtherAirport, departure.StopAirport, departure.Belts));
    }

    [Fact]
    public async Task A_row_of_the_other_direction_or_without_the_needed_data_is_skipped()
    {
        var client = new FakeClient(d => FlightDatasetResult.Completed([Departure(2), Arrival(1) with { ArrivalFlightNumber = null }], "UTC"));

        var flights = (await Loader(client).LoadAsync("AYT", CancellationToken.None)).Flights!;

        Assert.Single(flights);
        Assert.Equal("Departure", flights[0].Direction);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_failed_request_gives_no_flights_and_says_whether_to_try_again(bool retryable)
    {
        var client = new FakeClient(_ => FlightDatasetResult.Failed("unavailable", "x", retryable));

        var load = await Loader(client).LoadAsync("AYT", CancellationToken.None);

        Assert.Null(load.Flights);
        Assert.Equal(retryable, load.Retry);
        Assert.Single(client.Requests);
    }

    [Fact]
    public void A_live_update_after_the_request_marks_the_flight_newer_than_the_answer()
    {
        var live = new LiveFlightChanges(new Clock(_now));
        live.Record("ayt", "Arrival", "7");

        Assert.True(live.ChangedSince("AYT", "Arrival", "7", _now));
        Assert.False(live.ChangedSince("AYT", "Arrival", "7", _now.AddSeconds(1)));
        Assert.False(live.ChangedSince("AYT", "Departure", "7", _now));
        Assert.False(live.ChangedSince("OTHER", "Arrival", "7", _now));
    }

    private static FlightDatasetClient Client() =>
        new(new ServiceCollection().BuildServiceProvider(), new Clock(_now), NullLogger<FlightDatasetClient>.Instance);

    private static ReplyMessage Completed(string tenant, object[] rows, bool gzip = true, string status = "completed")
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = 1,
            requestId = Guid.NewGuid(),
            tenant,
            dataset = "flights",
            status,
            tenantTimeZone = "Europe/Istanbul",
            count = rows.Length,
            data = rows,
        }, JsonSerializerOptions.Web);
        return new ReplyMessage("dataset.reply", gzip ? "gzip" : null, gzip ? FlightDataset.Compress(json) : json);
    }

    [Fact]
    public void A_gzip_reply_gives_the_rows_and_the_time_zone()
    {
        var reply = Completed("AYT", [new { arrivalId = 5, arrivalAirlineCode = "TK", arrivalFlightNumber = "9", sta = "2026-12-26T09:10:00+03:00" }]);

        var result = Client().Read(reply, "r1", "AYT");

        Assert.True(result.IsCompleted);
        Assert.Equal("Europe/Istanbul", result.TimeZone);
        var row = Assert.Single(result.Rows!);
        Assert.Equal((5L, "TK", "9"), (row.ArrivalId, row.ArrivalAirlineCode, row.ArrivalFlightNumber));
        Assert.Equal(new DateTimeOffset(2026, 12, 26, 6, 10, 0, TimeSpan.Zero), row.Sta!.Value.ToUniversalTime());
    }

    [Fact]
    public void A_reply_for_another_tenant_is_refused()
    {
        var result = Client().Read(Completed("OTHER", []), "r1", "AYT");

        Assert.False(result.IsCompleted);
        Assert.False(result.Retryable);
        Assert.Equal(FlightDatasetClient.BadReply, result.ErrorCode);
    }

    [Fact]
    public void A_plain_error_reply_gives_its_code_and_retry_flag()
    {
        var json = Encoding.UTF8.GetBytes("""
            {"schemaVersion":1,"requestId":"r1","tenant":"AYT","dataset":"flights","status":"error",
             "error":{"code":"validation_failed","message":"no","retryable":false,"details":[{"field":"filters.endDate","code":"range_too_long","message":"m"}]}}
            """);

        var result = Client().Read(new ReplyMessage("dataset.error", null, json), "r1", "AYT");

        Assert.Equal(("validation_failed", false), (result.ErrorCode, result.Retryable));
        Assert.Null(result.Rows);
    }

    [Fact]
    public void An_unavailable_error_is_retryable()
    {
        var json = Encoding.UTF8.GetBytes("""{"status":"error","error":{"code":"unavailable","message":"db","retryable":true}}""");

        var result = Client().Read(new ReplyMessage("dataset.error", null, json), "r1", "AYT");

        Assert.Equal(("unavailable", true), (result.ErrorCode, result.Retryable));
    }

    [Fact]
    public void A_reply_that_cannot_be_read_is_retryable_and_never_throws()
    {
        var garbage = Client().Read(new ReplyMessage("dataset.reply", "gzip", [1, 2, 3]), "r1", "AYT");
        var notCompleted = Client().Read(Completed("AYT", [], status: "partial"), "r1", "AYT");

        Assert.All([garbage, notCompleted], r => Assert.True(!r.IsCompleted && r.Retryable && r.ErrorCode == FlightDatasetClient.BadReply));
    }

    [Fact]
    public async Task Without_a_broker_connection_the_request_fails_to_be_tried_again()
    {
        var result = await Client().RequestFlightsAsync("AYT", "A", new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 27), CancellationToken.None);

        Assert.False(result.IsCompleted);
        Assert.True(result.Retryable);
        Assert.Equal(FlightDatasetClient.NoBroker, result.ErrorCode);
    }

    [Fact]
    public void The_names_match_the_contract()
    {
        Assert.Equal("aeroflight.dataset-requests", FlightDataset.RequestExchange);
        Assert.Equal("aeroflight.dataset-replies", FlightDataset.ReplyExchange);
        Assert.Equal("aeroscanner.dataset-replies", FlightDataset.ReplyQueue);
        Assert.Equal("aeroscanner.dataset-replies.dead", FlightDataset.ReplyDeadQueue);
        Assert.Equal(FlightDataset.ReplyDeadQueue, RabbitMqConsumer.DeadLetterQueueOf(FlightDataset.ReplyQueue));
        Assert.Equal("dataset.requested", FlightDataset.RequestRoutingKey);
        Assert.Equal("scanner.abc", FlightDataset.ReplyKey("abc"));
    }
}
