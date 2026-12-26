using System.Text.Json;
using Aero.Flight.Application.Datasets;
using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.Metadatas.Queries;
using Aero.Flight.Application.OpsFlights.Queries;
using Aero.Flight.Contracts.Datasets;
using Aero.Flight.Contracts.Responses.Metadatas;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Flight.Infrastructure.Persistence.Interceptors;
using Aero.Shared.Application;
using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Aero.Flight.Tests;

// The dataset request handling without RabbitMQ: bytes in, the reply message out.
public class DatasetRequestProcessorTests
{
    private static readonly DateTimeOffset _noon = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly string _id = Guid.NewGuid().ToString();

    private sealed class Tenants : ITenantStore
    {
        private static TenantInfo Make(string id, bool active, bool flight) => new(id, id, "ZMA", active, flight
            ? [new TenantInterfaceInfo(TenantInterfaceSettingConst.FlightInterfaceCodeKey,
                [new TenantInterfaceSettingInfo(TenantInterfaceSettingConst.FlightHomeAirportKey, "ZMA")])]
            : []);

        private readonly Dictionary<string, TenantInfo> _all = new()
        {
            ["ltba"] = Make("ltba", true, true),
            ["off"] = Make("off", false, true),
            ["noflight"] = Make("noflight", true, false),
        };

        public Task<TenantInfo?> FindAsync(string tenantId, CancellationToken ct = default) => Task.FromResult(_all.GetValueOrDefault(tenantId));
        public Task<IReadOnlyList<TenantInfo>> GetActiveTenantsAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public void Invalidate() { }
    }

    private sealed class Config : IAeroConfigManager
    {
        public Task<string?> GetAsync(string configurationName, CancellationToken ct) => Task.FromResult<string?>("Europe/Istanbul");
        public Task<int> GetIntAsync(string configurationName, int fallback, CancellationToken ct) => Task.FromResult(fallback);
        public Task<IReadOnlyDictionary<string, string>> GetByPrefixAsync(string prefix, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());
        public Task SetAsync(string configurationName, string value, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class Keys : ISequenceKeyAllocator
    {
        private long _next = 100;

        public Task AssignAsync(DbContext context, IReadOnlyCollection<EntityEntry> added, CancellationToken ct)
        {
            foreach (var entry in added)
            {
                var id = entry.Property("Id");
                id.CurrentValue = _next++;
                id.IsTemporary = false;
            }

            return Task.CompletedTask;
        }
    }

    private sealed class ListHandler<TEntity, TResponse>(IReadOnlyList<TResponse> rows) : IQueryHandler<MetadataListQuery<TEntity>, IReadOnlyList<TResponse>>
    {
        public Task<IReadOnlyList<TResponse>> HandleAsync(MetadataListQuery<TEntity> query, CancellationToken ct) => Task.FromResult(rows);
    }

    private sealed class FlightsStub(Func<PagedResult<MergedFlightRow>> answer) : IQueryHandler<GetFlightsQuery, PagedResult<MergedFlightRow>>
    {
        public Task<PagedResult<MergedFlightRow>> HandleAsync(GetFlightsQuery query, CancellationToken ct) => Task.FromResult(answer());
    }

    private static async Task<IDatasetRequestProcessor> CreateAsync(string database, Func<PagedResult<MergedFlightRow>>? flightsAnswer = null)
    {
        var options = new DbContextOptionsBuilder<AeroFlightDbContext>().UseInMemoryDatabase(database)
            .AddInterceptors(new FlightOutboxInterceptor(new HttpContextAccessor(), TimeProvider.System, new Keys())).Options;
        await using (var seed = new AeroFlightDbContext(options))
        {
            foreach (var code in new[] { "SKD", "CNL", "LND" })
            {
                var status = (FlightStatus)Activator.CreateInstance(typeof(FlightStatus), nonPublic: true)!;
                seed.Entry(status).Property(s => s.Code).CurrentValue = code;
                seed.Entry(status).Property(s => s.Name).CurrentValue = code;
                seed.Add(status);
            }

            var type = (FlightType)Activator.CreateInstance(typeof(FlightType), nonPublic: true)!;
            seed.Entry(type).Property(t => t.Code).CurrentValue = "J";
            seed.Add(type);
            seed.Add(ArrivalFlight.Create("TK", "100", _noon, "LHR", "D"));
            seed.Add(DepartureFlight.Create("TK", "101", _noon.AddHours(2), "LHR", "D"));
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var services = new ServiceCollection();
        services.AddSingleton<ITenantStore, Tenants>();
        services.AddSingleton<IAeroConfigManager, Config>();
        services.AddSingleton<TimeProvider>(new FixedClock(_noon));
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddScoped(_ => new AeroFlightDbContext(options));
        services.AddScoped<IFlightDbContext>(sp => sp.GetRequiredService<AeroFlightDbContext>());
        services.AddScoped<IDataStoreContext>(sp => sp.GetRequiredService<AeroFlightDbContext>());
        services.AddScoped<IQueryHandler<GetFlightsQuery, PagedResult<MergedFlightRow>>>(sp => flightsAnswer is null
            ? new GetFlightsQueryHandler(sp.GetRequiredService<IFlightDbContext>(), sp.GetRequiredService<ITenantContext>(),
                sp.GetRequiredService<IAeroConfigManager>(), sp.GetRequiredService<TimeProvider>())
            : new FlightsStub(flightsAnswer));
        services.AddScoped<IQueryHandler<MetadataListQuery<Airport>, IReadOnlyList<AirportResponse>>>(
            _ => new ListHandler<Airport, AirportResponse>([new AirportResponse("ZMA", "ZMA", "LZMA", "Zeta", "Zeta", "ZZ", "UTC")]));
        services.AddScoped<IQueryHandler<MetadataListQuery<Gate>, IReadOnlyList<GateResponse>>>(
            _ => new ListHandler<Gate, GateResponse>([new GateResponse("A1", null, "T1", null, null, false, false), new GateResponse("A2", null, "T1", null, null, false, false)]));
        foreach (var missing in new[]
        {
            typeof((Airline, AirlineResponse)), typeof((Country, CountryResponse)), typeof((Terminal, TerminalResponse)), typeof((Counter, CounterResponse)),
            typeof((ArrivalBelt, ArrivalBeltResponse)), typeof((DepartureBelt, DepartureBeltResponse)), typeof((ParkPosition, ParkPositionResponse)),
        })
        {
            var args = missing.GenericTypeArguments;
            services.AddScoped(typeof(IQueryHandler<,>).MakeGenericType(typeof(MetadataListQuery<>).MakeGenericType(args[0]), typeof(IReadOnlyList<>).MakeGenericType(args[1])),
                _ => Activator.CreateInstance(typeof(ListHandler<,>).MakeGenericType(args), Array.CreateInstance(args[1], 0))!);
        }

        services.AddDatasetMessaging();
        services.AddSingleton(Options.Create(new DatasetOptions()));
        services.AddLogging();
        return services.BuildServiceProvider().GetRequiredService<IDatasetRequestProcessor>();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static string Body(string dataset = "flights", string filters = """{"startDate":"2026-12-25","endDate":"2026-12-27","direction":"A"}""",
        string tenant = "ltba", int schema = 1, string service = "fids") =>
        $$"""{"schemaVersion":{{schema}},"requestId":"{{_id}}","tenant":"{{tenant}}","dataset":"{{dataset}}","reply":{"service":"{{service}}"},"filters":{{filters}}}""";

    private static DatasetRequestInput Input(string body, string tenant = "ltba", string service = "fids") =>
        new(tenant, System.Text.Encoding.UTF8.GetBytes(body), _id, service);

    private static JsonElement Read(DatasetReplyMessage reply)
    {
        var json = reply.ContentEncoding == "gzip" ? DatasetGzip.Decompress(reply.Body.Span) : reply.Body.ToArray();
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    private static string ErrorCode(DatasetReplyMessage reply)
    {
        Assert.Equal(DatasetMessageTypes.Error, reply.Type);
        Assert.Null(reply.ContentEncoding);
        var root = Read(reply);
        Assert.Equal("error", root.GetProperty("status").GetString());
        return root.GetProperty("error").GetProperty("code").GetString()!;
    }

    private static async Task<DatasetReplyMessage> RunAsync(IDatasetRequestProcessor processor, DatasetRequestInput input) =>
        (await processor.ProcessAsync(input, TestContext.Current.CancellationToken))!;

    [Fact]
    public async Task A_flights_request_gets_one_gzip_reply_addressed_to_the_service_and_request()
    {
        var reply = await RunAsync(await CreateAsync(nameof(A_flights_request_gets_one_gzip_reply_addressed_to_the_service_and_request)), Input(Body()));

        Assert.Equal($"fids.{_id}", reply.RoutingKey);
        Assert.Equal(DatasetMessageTypes.Reply, reply.Type);
        Assert.Equal("gzip", reply.ContentEncoding);
        Assert.Equal(_id, reply.RequestId);
        Assert.Equal("flights", reply.Dataset);
        var root = Read(reply);
        Assert.Equal(reply.UncompressedBytes, DatasetGzip.Decompress(reply.Body.Span).Length);
        Assert.Equal("completed", root.GetProperty("status").GetString());
        Assert.Equal("Europe/Istanbul", root.GetProperty("tenantTimeZone").GetString());
        Assert.Equal(_id, root.GetProperty("requestId").GetString());
        Assert.Equal(1, root.GetProperty("count").GetInt32());
        var row = Assert.Single(root.GetProperty("data").EnumerateArray());
        Assert.Equal("100", row.GetProperty("arrivalFlightNumber").GetString());
    }

    [Fact]
    public async Task Direction_picks_arrivals_or_departures_and_statuses_narrow_the_rows()
    {
        var processor = await CreateAsync(nameof(Direction_picks_arrivals_or_departures_and_statuses_narrow_the_rows));
        var dates = """{"startDate":"2026-12-25","endDate":"2026-12-27","direction":"D"}""";
        var departures = Read(await RunAsync(processor, Input(Body(filters: dates))));
        Assert.Equal("101", Assert.Single(departures.GetProperty("data").EnumerateArray()).GetProperty("departureFlightNumber").GetString());

        var cancelled = """{"startDate":"2026-12-25","endDate":"2026-12-27","direction":"D","statuses":["CNL"]}""";
        Assert.Equal(0, Read(await RunAsync(processor, Input(Body(filters: cancelled)))).GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task A_metadata_request_gets_one_list_per_name_with_counts()
    {
        var processor = await CreateAsync(nameof(A_metadata_request_gets_one_list_per_name_with_counts));
        var some = Read(await RunAsync(processor, Input(Body("metadata", """{"names":["gates","airports"]}"""))));
        Assert.Equal(2, some.GetProperty("counts").GetProperty("gates").GetInt32());
        Assert.Equal(1, some.GetProperty("counts").GetProperty("airports").GetInt32());
        Assert.Equal("A2", some.GetProperty("data").GetProperty("gates")[1].GetProperty("code").GetString());

        var all = Read(await RunAsync(processor, Input(Body("metadata", "{}"))));
        Assert.Equal(MetadataDatasetNames.All.Count, all.GetProperty("counts").EnumerateObject().Count());
        Assert.Equal(3, all.GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Resources_choose_which_columns_are_filled()
    {
        var row = new MergedFlightRow(1, 2, "TK1", "TK", "1", "TK", "2", new DateOnly(2026, 12, 26), "SKD", "SKD", null, null, null, null, null, null, null,
            "G1", "G2", null, null, null, null, "B1", "C1", "P1", "P2", "B2");
        var gateOnly = FlightsDatasetProvider.KeepResources(row, ["gate"]);
        Assert.Equal(("G1", "G2", null, null, null, null, null), (gateOnly.ArrivalGates, gateOnly.DepartureGates, gateOnly.ArrivalBaggageBelts,
            gateOnly.DepartureBaggageBelts, gateOnly.DepartureCounters, gateOnly.ArrivalParkPositions, gateOnly.DepartureParkPositions));
        Assert.Same(row, FlightsDatasetProvider.KeepResources(row, []));
        var rest = FlightsDatasetProvider.KeepResources(row, ["Belt", "Counter", "ParkPosition"]);
        Assert.Equal((null, null, "B1", "B2", "C1", "P1", "P2"), (rest.ArrivalGates, rest.DepartureGates, rest.ArrivalBaggageBelts,
            rest.DepartureBaggageBelts, rest.DepartureCounters, rest.ArrivalParkPositions, rest.DepartureParkPositions));
    }

    [Fact]
    public async Task Errors_are_always_answered_with_a_code()
    {
        var processor = await CreateAsync(nameof(Errors_are_always_answered_with_a_code));

        Assert.Equal(DatasetErrorCodes.InvalidRequest, ErrorCode(await RunAsync(processor, Input("not json"))));
        Assert.Equal(DatasetErrorCodes.UnsupportedSchema, ErrorCode(await RunAsync(processor, Input(Body(schema: 2)))));
        Assert.Equal(DatasetErrorCodes.TenantNotFound, ErrorCode(await RunAsync(processor, Input(Body(tenant: "nobody"), "nobody"))));
        Assert.Equal(DatasetErrorCodes.TenantInactive, ErrorCode(await RunAsync(processor, Input(Body(tenant: "off"), "off"))));
        Assert.Equal(DatasetErrorCodes.NotAllowed,
            ErrorCode(await RunAsync(processor, Input(Body(tenant: "noflight", service: "scanner"), "noflight", "scanner"))));
        Assert.Equal(DatasetErrorCodes.ValidationFailed,
            ErrorCode(await RunAsync(processor, Input(Body(filters: """{"startDate":"2026-12-20","endDate":"2026-12-27","direction":"X"}""")))));
    }

    [Fact]
    public async Task A_status_the_tenant_does_not_have_is_a_validation_failure_with_details()
    {
        var processor = await CreateAsync(nameof(A_status_the_tenant_does_not_have_is_a_validation_failure_with_details));
        var filters = """{"startDate":"2026-12-25","endDate":"2026-12-27","direction":"A","statuses":["SKD","XXX"],"flightTypeCodes":["Q"]}""";
        var reply = await RunAsync(processor, Input(Body(filters: filters)));
        Assert.Equal(DatasetErrorCodes.ValidationFailed, ErrorCode(reply));
        var details = Read(reply).GetProperty("error").GetProperty("details").EnumerateArray().Select(d => d.GetProperty("field").GetString()).ToList();
        Assert.Equal(["filters.statuses[1]", "filters.flightTypeCodes[0]"], details);
    }

    [Fact]
    public async Task A_request_that_cannot_be_addressed_gets_no_reply()
    {
        var processor = await CreateAsync(nameof(A_request_that_cannot_be_addressed_gets_no_reply));
        var ct = TestContext.Current.CancellationToken;
        Assert.Null(await processor.ProcessAsync(new DatasetRequestInput("ltba", "x"u8.ToArray(), "no-guid", "fids"), ct));
        Assert.Null(await processor.ProcessAsync(new DatasetRequestInput("ltba", "x"u8.ToArray(), _id, "evil"), ct));
        Assert.Null(await processor.ProcessAsync(new DatasetRequestInput("ltba", "x"u8.ToArray(), null, null), ct));
    }

    [Fact]
    public async Task The_service_and_id_can_come_from_the_body_when_the_headers_are_missing()
    {
        var processor = await CreateAsync(nameof(The_service_and_id_can_come_from_the_body_when_the_headers_are_missing));
        var reply = await RunAsync(processor, new DatasetRequestInput("ltba", System.Text.Encoding.UTF8.GetBytes(Body()), null, null));
        Assert.Equal($"fids.{_id}", reply.RoutingKey);
    }

    [Fact]
    public async Task More_than_a_thousand_flights_is_result_too_large()
    {
        var processor = await CreateAsync(nameof(More_than_a_thousand_flights_is_result_too_large),
            () => new PagedResult<MergedFlightRow>([], 1, 1000, 1001));
        Assert.Equal(DatasetErrorCodes.ResultTooLarge, ErrorCode(await RunAsync(processor, Input(Body()))));
    }

    [Theory]
    [InlineData(typeof(TimeoutException), DatasetErrorCodes.Unavailable, true)]
    [InlineData(typeof(InvalidOperationException), DatasetErrorCodes.InternalError, true)]
    public async Task A_failure_is_answered_as_a_retryable_error(Type failure, string code, bool retryable)
    {
        var processor = await CreateAsync(nameof(A_failure_is_answered_as_a_retryable_error) + code,
            () => throw (Exception)Activator.CreateInstance(failure, "secret detail")!);
        var reply = await RunAsync(processor, Input(Body()));
        Assert.Equal(code, ErrorCode(reply));
        Assert.Equal(retryable, Read(reply).GetProperty("error").GetProperty("retryable").GetBoolean());
        Assert.DoesNotContain("secret detail", System.Text.Encoding.UTF8.GetString(reply.Body.Span));
    }

    [Fact]
    public void A_reply_above_the_byte_limits_is_result_too_large()
    {
        var builder = new DatasetReplyBuilder(TimeProvider.System);
        var random = new Random(1);
        var noise = new byte[DatasetLimits.MaxCompressedBytes + 100_000];
        random.NextBytes(noise);
        var big = builder.Success("fids", _id, "ltba", "flights", "UTC", 1, null, new[] { Convert.ToBase64String(noise) });
        Assert.Equal(DatasetErrorCodes.ResultTooLarge, ErrorCode(big));

        var huge = builder.Success("fids", _id, "ltba", "flights", "UTC", 1, null, new[] { new string('a', DatasetLimits.MaxUncompressedBytes + 1) });
        Assert.Equal(DatasetErrorCodes.ResultTooLarge, ErrorCode(huge));

        var fine = builder.Success("fids", _id, "ltba", "flights", "UTC", 1, null, new[] { new string('a', 100_000) });
        Assert.Equal(DatasetMessageTypes.Reply, fine.Type);
        Assert.True(fine.Body.Length < 1000);
    }

    [Fact]
    public void Gzip_round_trips_and_refuses_a_bomb()
    {
        var data = System.Text.Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("flight,", 5000)));
        Assert.Equal(data, DatasetGzip.Decompress(DatasetGzip.Compress(data)));
        var bomb = DatasetGzip.Compress(new byte[2_000_000]);
        Assert.Throws<InvalidDataException>(() => DatasetGzip.Decompress(bomb, 1_000_000));
    }
}
