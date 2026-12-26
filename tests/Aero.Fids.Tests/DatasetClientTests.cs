using Aero.Fids.Application.Datasets;
using Aero.Fids.Domain.Flights;
using Aero.Fids.Web.Datasets;
using Aero.Flight.Contracts.Datasets;
using Aero.Shared.Messaging.Infrastructure.RabbitMq;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text;
using System.Text.Json;

namespace Aero.Fids.Tests;

public class DatasetClientTests
{
    private const string _tenant = "LTBA";
    private static readonly DateTimeOffset _now = new(2026, 12, 26, 8, 0, 0, TimeSpan.Zero);
    private static readonly DatasetFilters _filters = FlightDatasetRequests.Flights("Arrival", new DateOnly(2026, 12, 26));

    private static Task<DatasetResult<List<MergedFlightRow>>> Ask(DatasetClient client, CancellationToken? ct = null) =>
        client.RequestAsync<List<MergedFlightRow>>(_tenant, DatasetNames.Flights, _filters, ct ?? TestContext.Current.CancellationToken);

    private static byte[] Gzip<T>(DatasetReply<T> reply) => DatasetGzip.Compress(JsonSerializer.SerializeToUtf8Bytes(reply, DatasetJson.Options));

    private static DatasetReply<List<MergedFlightRow>> Completed(string requestId, string tenant = _tenant, string dataset = DatasetNames.Flights) =>
        new(1, requestId, tenant, dataset, DatasetStatuses.Completed, _now, "Europe/Istanbul", 1, null, [Row()]);

    private static MergedFlightRow Row() => new(
        100, null, "ZA100", "ZA", "100", null, null, new DateOnly(2026, 12, 26), "SKD", null,
        _now, null, null, null, null, "ZME", null, "A1", null, null, null, null, null, null, null, null, null);

    private sealed class Transport(Func<Guid, byte[], Task>? onSend = null) : IDatasetTransport
    {
        public List<(string Tenant, Guid Id, byte[] Body)> Sent { get; } = [];

        public Task SendAsync(string tenantId, Guid requestId, ReadOnlyMemory<byte> body, CancellationToken ct)
        {
            Sent.Add((tenantId, requestId, body.ToArray()));
            return onSend?.Invoke(requestId, body.ToArray()) ?? Task.CompletedTask;
        }
    }

    private static DatasetClient Client(Transport transport, TimeSpan? timeout = null) =>
        new(transport, new FakeClock(_now), NullLogger<DatasetClient>.Instance, timeout ?? TimeSpan.FromSeconds(5));

    [Fact]
    public async Task The_request_has_the_contract_envelope_and_the_filters()
    {
        var transport = new Transport();
        var client = Client(transport, TimeSpan.FromMilliseconds(50));

        await Ask(client);

        var (tenant, id, body) = Assert.Single(transport.Sent);
        Assert.Equal(_tenant, tenant);
        var request = JsonSerializer.Deserialize<DatasetRequest>(body, DatasetJson.Options)!;
        Assert.Equal(1, request.SchemaVersion);
        Assert.Equal(id.ToString(), request.RequestId);
        Assert.Equal(_tenant, request.Tenant);
        Assert.Equal("flights", request.Dataset);
        Assert.Equal("fids", request.Reply!.Service);
        Assert.Equal(_now, request.RequestedAt);
        Assert.Equal(new DateOnly(2026, 12, 25), request.Filters!.StartDate);
        Assert.Equal(new DateOnly(2026, 12, 27), request.Filters.EndDate);
        Assert.Equal("A", request.Filters.Direction);
        Assert.Equal(["J"], request.Filters.FlightTypeCodes);
        Assert.True((request.Filters.EndDate!.Value.DayNumber - request.Filters.StartDate!.Value.DayNumber) <= DatasetLimits.MaxRangeDays);
        using var json = JsonDocument.Parse(body);
        Assert.Equal("2026-12-25", json.RootElement.GetProperty("filters").GetProperty("startDate").GetString());
    }

    [Fact]
    public async Task A_gzip_reply_is_matched_by_request_id_even_when_it_comes_before_the_send_returns()
    {
        DatasetClient? client = null;
        var transport = new Transport((id, _) =>
        {
            Assert.True(client!.Complete(_tenant, id.ToString(), Gzip(Completed(id.ToString()))));
            return Task.CompletedTask;
        });
        client = Client(transport);

        var result = await Ask(client);

        Assert.True(result.Succeeded);
        Assert.Equal("Europe/Istanbul", result.TenantTimeZone);
        Assert.Equal(100, Assert.Single(result.Data!).ArrivalId);
        Assert.Equal(0, client.PendingCount);
    }

    [Fact]
    public async Task An_error_reply_gives_the_code_the_retry_flag_and_the_reasons()
    {
        DatasetClient? client = null;
        var transport = new Transport((id, _) =>
        {
            var error = new DatasetReply<List<MergedFlightRow>>(1, id.ToString(), _tenant, "flights", DatasetStatuses.Error, _now, Error: new DatasetError(
                DatasetErrorCodes.ValidationFailed, "The request is not valid. See details.", false, null,
                [new DatasetErrorDetail("filters.endDate", DatasetDetailCodes.RangeTooLong, "endDate is 6 days after startDate; the maximum is 3.")]));
            client!.Complete(_tenant, id.ToString(), JsonSerializer.SerializeToUtf8Bytes(error, DatasetJson.Options)); // plain, not compressed
            return Task.CompletedTask;
        });
        client = Client(transport);

        var result = await Ask(client);

        var failure = Assert.IsType<DatasetFailure>(result.Failure);
        Assert.Equal("validation_failed", failure.Code);
        Assert.False(failure.Retryable);
        Assert.Equal(["filters.endDate: endDate is 6 days after startDate; the maximum is 3."], failure.Reasons);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task No_reply_in_time_is_a_timeout_and_a_late_reply_is_ignored()
    {
        var transport = new Transport();
        var client = Client(transport, TimeSpan.FromMilliseconds(50));

        var result = await Ask(client);

        Assert.Equal(DatasetFailureCodes.Timeout, result.Failure!.Code);
        Assert.True(result.Failure.Retryable);
        Assert.Equal(0, client.PendingCount);
        var id = transport.Sent.Single().Id.ToString();
        Assert.False(client.Complete(_tenant, id, Gzip(Completed(id))));
    }

    [Fact]
    public async Task A_reply_for_another_tenant_or_another_request_is_ignored()
    {
        DatasetClient? client = null;
        var transport = new Transport((id, _) =>
        {
            Assert.False(client!.Complete("OTHER", id.ToString(), Gzip(Completed(id.ToString(), "OTHER"))));
            Assert.False(client.Complete(_tenant, Guid.NewGuid().ToString(), Gzip(Completed(id.ToString()))));
            Assert.False(client.Complete(_tenant, "not-a-guid", Array.Empty<byte>()));
            return Task.CompletedTask;
        });
        client = Client(transport, TimeSpan.FromMilliseconds(100));

        var result = await Ask(client);

        Assert.Equal(DatasetFailureCodes.Timeout, result.Failure!.Code);
    }

    [Fact]
    public async Task A_reply_whose_body_names_another_request_or_tenant_is_invalid()
    {
        DatasetClient? client = null;
        var transport = new Transport((id, _) =>
        {
            client!.Complete(_tenant, id.ToString(), Gzip(Completed(Guid.NewGuid().ToString())));
            return Task.CompletedTask;
        });
        client = Client(transport);

        Assert.Equal(DatasetFailureCodes.InvalidReply, (await Ask(client)).Failure!.Code);
    }

    [Theory]
    [InlineData("corrupt gzip")]
    [InlineData("not json")]
    public async Task An_unreadable_reply_is_an_invalid_reply_not_an_exception(string kind)
    {
        DatasetClient? client = null;
        var transport = new Transport((id, _) =>
        {
            var body = kind == "corrupt gzip" ? [0x1f, 0x8b, 1, 2, 3, 4] : Encoding.UTF8.GetBytes("<html>");
            client!.Complete(_tenant, id.ToString(), body);
            return Task.CompletedTask;
        });
        client = Client(transport);

        var result = await Ask(client);

        Assert.Equal(DatasetFailureCodes.InvalidReply, result.Failure!.Code);
    }

    [Fact]
    public async Task A_transport_failure_is_a_send_failed_result_and_leaves_nothing_pending()
    {
        var client = Client(new Transport((_, _) => throw new InvalidOperationException("broker down")));

        var result = await Ask(client);

        Assert.Equal(DatasetFailureCodes.SendFailed, result.Failure!.Code);
        Assert.Equal(0, client.PendingCount);
    }

    [Fact]
    public async Task A_caller_that_cancels_stops_waiting_and_leaves_nothing_pending()
    {
        var client = Client(new Transport());
        using var cts = new CancellationTokenSource();

        var ask = Ask(client, cts.Token);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ask);
        Assert.Equal(0, client.PendingCount);
    }

    [Fact]
    public async Task Concurrent_requests_get_their_own_replies()
    {
        DatasetClient? client = null;
        var transport = new Transport(async (id, _) =>
        {
            await Task.Delay(Random.Shared.Next(1, 20));
            client!.Complete(_tenant, id.ToString(), Gzip(Completed(id.ToString())));
        });
        client = Client(transport);

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Ask(client)));

        Assert.All(results, r => Assert.True(r.Succeeded));
        Assert.Equal(10, transport.Sent.Select(s => s.Id).Distinct().Count());
    }

    [Fact]
    public async Task The_metadata_reply_reads_the_lower_case_list_names()
    {
        DatasetClient? client = null;
        var transport = new Transport((id, _) =>
        {
            var json = $$$"""
                {"schemaVersion":1,"requestId":"{{{id}}}","tenant":"LTBA","dataset":"metadata","status":"completed","generatedAt":"2026-12-26T08:00:00Z",
                 "tenantTimeZone":"Europe/Istanbul","counts":{"airports":1},
                 "data":{"airports":[{"code":"ESB","iataCode":"ESB","icaoCode":"LTAC","name":"Ankara","displayName":"Ankara","countryCode":"TR"}],
                         "gates":[{"code":"A1","terminalCode":"T1","description":null}],
                         "arrivalbelts":[{"code":"1","terminalCode":null,"description":null}],"parkpositions":[{"code":"P3"}]}}
                """;
            client!.Complete(_tenant, id.ToString(), DatasetGzip.Compress(Encoding.UTF8.GetBytes(json)));
            return Task.CompletedTask;
        });
        client = Client(transport);

        var result = await client.RequestMetadataAsync(_tenant, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal("Europe/Istanbul", result.TenantTimeZone);
        Assert.Equal("Ankara", Assert.Single(result.Data!.Airports!).Name);
        Assert.Equal("A1", Assert.Single(result.Data.Gates!).Code);
        Assert.Equal("1", Assert.Single(result.Data.ArrivalBelts!).Code);
        Assert.Equal("P3", Assert.Single(result.Data.ParkPositions!).Code);
        var request = JsonSerializer.Deserialize<DatasetRequest>(transport.Sent.Single().Body, DatasetJson.Options)!;
        Assert.Equal(MetadataDatasetNames.All, request.Filters!.Names);
    }

    [Fact]
    public async Task The_reply_consumer_hands_the_bytes_to_the_request_named_by_the_routing_key()
    {
        DatasetClient? client = null;
        var consumer = new DatasetReplyConsumerProbe(() => client!);
        var transport = new Transport((id, _) =>
        {
            var body = Gzip(Completed(id.ToString()));
            Assert.True(consumer.Route(new ConsumedMessage(_tenant, $"fids.{Guid.NewGuid()}", body, Guid.NewGuid()))); // nobody waits for it: acknowledged, no effect
            Assert.Equal(1, client!.PendingCount);
            Assert.True(consumer.Route(new ConsumedMessage(_tenant, $"fids.{id}", body, Guid.NewGuid())));
            return Task.CompletedTask;
        });
        client = Client(transport);

        Assert.True((await Ask(client)).Succeeded);
    }

    // The consumer needs a broker connection only to start; Route does not.
    private sealed class DatasetReplyConsumerProbe(Func<DatasetClient> client)
    {
        public bool Route(ConsumedMessage message) => new DatasetReplyConsumer(null!, client(), NullLogger<DatasetReplyConsumer>.Instance).Route(message);
    }
}
