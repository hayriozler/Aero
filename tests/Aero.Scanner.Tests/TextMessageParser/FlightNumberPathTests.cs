using System.Net;
using System.Text.Json;
using Aero.Flight.Application.OpsFlights;
using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Application.OpsFlights.Queries;
using Aero.Flight.Application.OpsFlights.Resources;
using Aero.Flight.Application.Rules;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Ops.Resources;
using Aero.Flight.Domain.Rules;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Flight.Infrastructure.Persistence.Interceptors;
using Aero.Scanner.Application.Flights;
using Aero.Scanner.Application.TextMessages;
using Aero.Scanner.DataExchange.AeroFlightSource;
using Aero.Scanner.Domain.Aggregates.HandlingContracts;
using Aero.Shared.Application;
using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Elements;
using Aero.TextMessageParser.Domain.Elements.Validators;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aero.Scanner.Tests.TextMessageParser;

/// <summary>
/// The whole way of a flight number: a flight created in Aero Flight, read by the Scanner from the Flight API, then a BSM for it
/// (PostgreSQL, Docker; Aero Flight runs on the in-memory provider).
/// </summary>
[Trait("Kind", "Postgres")]
public class FlightNumberPathTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private const string _tag = "0220123456";
    private static readonly DateTimeOffset _now = new(2026, 11, 12, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly _day = new(2026, 11, 12);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory(DisplayName = "A departure created in Aero Flight takes the bag of a BSM for it")]
    [InlineData("TK100", "100", ".F/TK100/12NOV/AMS")]
    [InlineData("TK100", "100", ".F/TK0100/12NOV/AMS")]
    [InlineData("TK1234", "1234", ".F/TK1234/12NOV/AMS")]
    public async Task Departure(string aodbNumber, string stored, string flightElement)
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await LoadFromAeroFlightAsync(cs, service => service.CreateDepartureAsync(
            new DepartureFlightCreationInput("TK", aodbNumber, _now.AddHours(2), "AMS"), Ct));

        await using var db = ScannerPostgresFixture.CreateContext(cs);
        Assert.Equal(stored, await StoredNumberAsync(db));

        var (airline, number) = Read(flightElement);
        var message = new ParsedMessageResponse(1, 1, "BSM", null, 'L', "IST", airline, number, "12NOV", "AMS", true, true, null, [_tag], [],
            new ParsedPassengerResponse('C', "DOE/JOHN", "001", "123", 'Y', null, "12A"), null, _now.UtcDateTime, FlightDay: _day);

        Assert.Equal(ApplyOutcome.Applied, await ScannerPostgresFixture.Applier(db).ApplyBagEventAsync(message, Ct));
    }

    [Theory(DisplayName = "An arrival created in Aero Flight takes the bag of a BSM for it")]
    [InlineData("TK100", "100", ".I/TK100/12NOV/JFK")]
    [InlineData("TK1234", "1234", ".I/TK1234/12NOV/JFK")]
    public async Task Arrival(string aodbNumber, string stored, string flightElement)
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await LoadFromAeroFlightAsync(cs, service => service.CreateArrivalAsync(
            new ArrivalFlightCreationInput("TK", aodbNumber, _now.AddHours(2), "JFK"), Ct));

        await using var db = ScannerPostgresFixture.CreateContext(cs);
        Assert.Equal(stored, await StoredNumberAsync(db));

        var (airline, number) = Read(flightElement);
        var message = new ArrivalBaggageEventResponse(1, 1, "BSM", _now.UtcDateTime, null, 'X', "IST", airline, number, "12NOV", "JFK", 'Y', _tag, null, [],
            new ParsedPassengerResponse('C', "DOE/JOHN", "001", "123", 'Y', null, "12A"), null, _now.UtcDateTime, _day);

        Assert.Equal(ApplyOutcome.Applied, await ScannerPostgresFixture.Applier(db).ApplyArrivalBagEventAsync(message, Ct));
    }

    // The airline as the Flight reference data keys it: Code is the ICAO code, the IATA code of messages and contracts is beside it.
    // An airline without an IATA code has its Code in that column (ResourceSeeder), and its messages use that code.
    [Theory(DisplayName = "A departure of an airline keyed by ICAO code takes the bag of a BSM and gets the handler of the contract")]
    [InlineData("QTR", "QR", "QTR9801", "QR", ".F/QR9801/12NOV/DOH")]
    [InlineData("QTR", "QR", "QR9801", "QR", ".F/QR9801/12NOV/DOH")]
    [InlineData("XYZ", "XYZ", "XYZ9801", "XYZ", ".F/XYZ9801/12NOV/DOH")]
    public async Task Departure_from_the_flight_list_matches_on_the_iata_code(
        string airlineCode, string iataCode, string aodbNumber, string expected, string flightElement)
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await AddContractAsync(cs, expected);
        await LoadFromAeroFlightAsync(cs, service => service.CreateDepartureAsync(
            new DepartureFlightCreationInput(airlineCode, aodbNumber, _now.AddHours(2), "DOH"), Ct),
            Airline.Create(airlineCode, iataCode));

        await AssertTakesTheBagAsync(cs, expected, flightElement);
    }

    [Theory(DisplayName = "The same from the flight update Aero Flight publishes")]
    [InlineData("QTR", "QR", "QTR9801", "QR", ".F/QR9801/12NOV/DOH")]
    [InlineData("XYZ", "XYZ", "XYZ9801", "XYZ", ".F/XYZ9801/12NOV/DOH")]
    public async Task Departure_from_a_flight_update_matches_on_the_iata_code(
        string airlineCode, string iataCode, string aodbNumber, string expected, string flightElement)
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await AddContractAsync(cs, expected);

        // Aero Flight's own outbox interceptor writes the event when the flight is saved.
        var options = new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseInMemoryDatabase("flight-" + Guid.NewGuid())
            .AddInterceptors(new FlightOutboxInterceptor(new HttpContextAccessor(), new FixedClock(_now), new Keys()))
            .Options;
        await using var aodb = new AeroFlightDbContext(options);
        aodb.Add(Airline.Create(airlineCode, iataCode));
        await aodb.SaveChangesAsync(Ct);
        aodb.Add(Aero.Flight.Domain.Ops.DepartureFlight.Create(airlineCode, aodbNumber, _now.AddHours(2), "DOH", "I"));
        await aodb.SaveChangesAsync(Ct);
        using var payload = JsonDocument.Parse((await aodb.OutboxMessageSet.SingleAsync(Ct)).Payload);

        var flight = AeroFlightMessageMapper.Map(payload.RootElement);
        Assert.NotNull(flight);
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
            await new FlightSyncService(db, new UtcStation(), ScannerPostgresFixture.Inbox(db)).ApplyAsync([flight], Ct);

        await AssertTakesTheBagAsync(cs, expected, flightElement);
    }

    private static async Task AddContractAsync(string cs, string airlineCode)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        db.CompanySet.Add(Aero.Scanner.Domain.Aggregates.Companies.Company.Create("CLB", "Celebi", Aero.Scanner.Domain.Enums.CompanyType.HandlingAgent));
        db.HandlingContractSet.Add(AirlineHandlingContract.Create(airlineCode, "CLB", _now.UtcDateTime.AddDays(-1), _now.UtcDateTime.AddDays(1)));
        await db.SaveChangesAsync(Ct);
    }

    private static async Task AssertTakesTheBagAsync(string cs, string airlineCode, string flightElement)
    {
        await using var db = ScannerPostgresFixture.CreateContext(cs);
        var stored = await db.DepartureFlightSet.SingleAsync(Ct);
        Assert.Equal((airlineCode, "9801", "CLB"), (stored.AirlineCode, stored.FlightNumber, stored.HandlingCompanyCode));

        var (airline, number) = Read(flightElement);
        var message = new ParsedMessageResponse(1, 1, "BSM", null, 'L', "IST", airline, number, "12NOV", "DOH", true, true, null, [_tag], [],
            new ParsedPassengerResponse('C', "DOE/JOHN", "001", "123", 'Y', null, "12A"), null, _now.UtcDateTime, FlightDay: _day);

        Assert.Equal(ApplyOutcome.Applied, await ScannerPostgresFixture.Applier(db).ApplyBagEventAsync(message, Ct));
    }

    private sealed class Keys : ISequenceKeyAllocator
    {
        private long _next = 1000;

        public Task AssignAsync(DbContext context, IReadOnlyCollection<EntityEntry> added, CancellationToken ct)
        {
            foreach (var id in added.Select(e => e.Property("Id")))
            {
                id.CurrentValue = _next++;
                id.IsTemporary = false;
            }

            return Task.CompletedTask;
        }
    }

    private static async Task<string> StoredNumberAsync(Aero.Scanner.Infrastructure.AeroScanDataContext db) =>
        (await db.DepartureFlightSet.Select(f => f.FlightNumber).ToListAsync(Ct))
        .Concat(await db.ArrivalFlightSet.Select(f => f.FlightNumber).ToListAsync(Ct)).Single();

    // The airline code and number as the parser's own flight element reads them from a message line.
    private static (string Airline, string Number) Read(string line)
    {
        var fields = line.Split('/').Select(f => f.AsMemory()).ToArray();
        var detail = new ElementDetail(line.AsMemory(0, 3), line.AsMemory(), fields, 2 + line.Length, ElementRequirement.Mandatory);
        if (line.StartsWith(".F", StringComparison.Ordinal))
        {
            var departing = (OutboundFlightElement)new OutboundFlightElement(new OutboundFlightElementValidator()).Parse(detail).Element;
            return (departing.AirlineCode, departing.FlightNumber);
        }

        var arriving = (InboundFlightElement)new InboundFlightElement(new InboundFlightElementValidator()).Parse(detail).Element;
        return (arriving.AirlineCode, arriving.FlightNumber);
    }

    // Creates the flight with Aero Flight's own service, lists it with its own query (what GET /api/flights returns), lets the
    // Scanner's loader read that answer and applies the result to the Scanner database.
    private static async Task LoadFromAeroFlightAsync(string cs, Func<IFlightCreationService, Task> create, Airline? airline = null)
    {
        var options = new DbContextOptionsBuilder<AeroFlightDbContext>().UseInMemoryDatabase("flight-" + Guid.NewGuid()).Options;
        await using var aodb = new AeroFlightDbContext(options);
        var aeroFlight = new StubAeroFlight();
        if (airline is not null)
        {
            aodb.Add(airline);
            await aodb.SaveChangesAsync(Ct);
        }

        await create(new FlightCreationService(aodb, aeroFlight, aeroFlight, aeroFlight, aeroFlight));

        var rows = await new GetFlightsQueryHandler(aodb, aeroFlight, aeroFlight, new FixedClock(_now))
            .HandleAsync(new GetFlightsQuery(_day, _day, null, null, null, null, null, null, null, 1, 1000), Ct);

        var http = new FlightApi(rows);
        var sessions = new AeroFlightApiSessions(http, new AeroFlightClientSettings("secret"), new FixedClock(_now), NullLogger<AeroFlightApiSessions>.Instance);
        var flights = await new AeroFlightLoader(http, sessions, new FixedClock(_now), NullLogger<AeroFlightLoader>.Instance).LoadAsync("AYT", Ct);
        Assert.NotNull(flights);

        await using var db = ScannerPostgresFixture.CreateContext(cs);
        await new FlightSyncService(db, new UtcStation(), ScannerPostgresFixture.Inbox(db)).ApplyAsync(flights, Ct);
    }

    private sealed class FlightApi(PagedResult<MergedFlightRow> rows) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { BaseAddress = new Uri("http://flight-api") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            object body = url.EndsWith("client-token", StringComparison.Ordinal)
                ? new { data = new { token = "t", expiresAt = _now.AddHours(1), timeZone = "UTC" } }
                // The loader asks for each direction on its own, as the API filters them.
                : new
                {
                    data = rows.Items.Where(r => url.Contains("direction=Arrival", StringComparison.Ordinal) ? r.ArrivalId != null : r.DepartureId != null),
                    pagination = new { page = 1, pageSize = 1000, totalCount = rows.TotalCount, totalPages = 1 },
                };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body, options: JsonSerializerOptions.Web) });
        }
    }

    // The parts of Aero Flight that a flight number does not pass through.
    private sealed class StubAeroFlight : IRuleEngine, IFlightCountryTypeResolver, IFlightAutoLinker, IResourceDefaultStatusResolver,
        ITenantContext, IAeroConfigManager
    {
        public Task EvaluateAsync(RuleTrigger trigger, OpsFlight flight, CancellationToken ct) => Task.CompletedTask;
        public Task<string> ResolveAsync(IEnumerable<string?> airportCodes, CancellationToken ct) => Task.FromResult("I");
        public Task TryLinkArrivalAsync(Aero.Flight.Domain.Ops.ArrivalFlight flight, CancellationToken ct) => Task.CompletedTask;
        public Task TryLinkDepartureAsync(Aero.Flight.Domain.Ops.DepartureFlight flight, CancellationToken ct) => Task.CompletedTask;
        public Task<string?> ResolveDefaultStatusCodeAsync<TResource>(CancellationToken ct) where TResource : ResourceBase => Task.FromResult<string?>(null);
        public Task<string?> ResolveCloseStatusCodeAsync<TResource>(CancellationToken ct) where TResource : ResourceBase => Task.FromResult<string?>(null);
        public Task<IResourceStatus?> FindByCodeAsync<TResource>(string code, CancellationToken ct) where TResource : ResourceBase => Task.FromResult<IResourceStatus?>(null);
        public Task EnsureDefaultStatusAsync<TResource>(TResource resource, CancellationToken ct) where TResource : ResourceBase => Task.CompletedTask;
        public string TenantId => "AYT";
        public bool IsResolved => true;
        public string? GetSettingValue(string key) => "AYT";
        public Task<string?> GetSettingValueAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<string?>("AYT");
        public void Set(TenantInfo tenant) { }
        public Task<string?> GetAsync(string configurationName, CancellationToken ct) => Task.FromResult<string?>(null);
        public Task<int> GetIntAsync(string configurationName, int fallback, CancellationToken ct) => Task.FromResult(fallback);
        public Task<IReadOnlyDictionary<string, string>> GetByPrefixAsync(string prefix, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());
        public Task SetAsync(string configurationName, string value, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class UtcStation : ITenantTimeZone
    {
        public DateOnly LocalDate(DateTime utc) => DateOnly.FromDateTime(utc);
        public DateTime ToUtc(DateTime local) => DateTime.SpecifyKind(local, DateTimeKind.Utc);
    }
}
