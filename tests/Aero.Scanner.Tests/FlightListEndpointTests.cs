using System.Net;
using System.Text.Json;
using Aero.Scanner.Api.Endpoints;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Enums;
using Aero.Scanner.Infrastructure;
using Aero.Scanner.Tests.TextMessageParser;
using Aero.Scanner.Tests.Tracking;
using Microsoft.Extensions.DependencyInjection;

namespace Aero.Scanner.Tests;

/// <summary>Which flights the arrival and departure flight routes show (PostgreSQL, Docker).</summary>
[Trait("Kind", "Postgres")]
// Alone: these save through the audit interceptor, see ScannerInboxCollection.
[Collection(nameof(ScannerInboxTests))]
public class FlightListEndpointTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory(DisplayName = "The list is windowed, filtered and scoped to the company; a single flight is found by id")]
    [InlineData("arrival")]
    [InlineData("departure")]
    public async Task Flights(string direction)
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var app = await TrackingApiHost.StartAsync(cs, app =>
        {
            app.MapArrivalFlightEndpoints();
            app.MapDepartureFlightEndpoints();
        });

        var now = DateTime.UtcNow;
        var ids = new Dictionary<string, int>();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AeroScanDataContext>();
            db.CompanySet.AddRange(Company.Create("CLB", "Celebi", CompanyType.HandlingAgent), Company.Create("HVS", "Havas", CompanyType.HandlingAgent));
            var arrival = direction == "arrival";
            var flights = new[]
            {
                (Number: "100", Airline: "TK", At: now, Company: "CLB", Done: false),
                (Number: "200", Airline: "LH", At: now.AddHours(1), Company: "CLB", Done: false),
                (Number: "300", Airline: "TK", At: now.AddHours(2), Company: "HVS", Done: false),
                (Number: "400", Airline: "TK", At: now.AddHours(3), Company: "CLB", Done: true),
                (Number: "500", Airline: "TK", At: now.AddDays(10), Company: "CLB", Done: false),
            };
            var added = new List<(string Number, Func<int> Id)>();
            foreach (var f in flights)
            {
                var day = DateOnly.FromDateTime(f.At);
                if (arrival)
                {
                    var flight = ArrivalFlight.Create("R" + f.Number, f.Airline, f.Number, "LHR", "LHR", f.At, day, null);
                    flight.SetHandlingCompany(f.Company);
                    if (f.Done) flight.SetFlightStatus(ArrivalFlightStatus.Cancelled);
                    db.ArrivalFlightSet.Add(flight);
                    added.Add((f.Number, () => flight.Id));
                }
                else
                {
                    var flight = DepartureFlight.Create("R" + f.Number, f.Airline, f.Number, "LHR", "LHR", f.At, day, null);
                    flight.SetHandlingCompany(f.Company);
                    if (f.Done) flight.SetFlightStatus(DepartureFlightStatus.Cancelled);
                    db.DepartureFlightSet.Add(flight);
                    added.Add((f.Number, () => flight.Id));
                }
            }
            await db.SaveChangesAsync(Ct);
            foreach (var (number, id) in added)
                ids[number] = id();
        }

        using var airport = TrackingApiHost.Client(app, SystemDefinedRoles.Admin, "AYT");
        airport.DefaultRequestHeaders.Add(TrackingApiHost.CompanyTypeHeader, nameof(CompanyType.AirportOperator));
        using var agent = TrackingApiHost.Client(app, SystemDefinedRoles.BaggageAgent, "CLB");
        var route = $"/api/{direction}/flights";

        async Task<string> NumbersAsync(HttpClient client, string query)
        {
            var json = await client.GetStringAsync(route + query, Ct);
            using var document = JsonDocument.Parse(json);
            return string.Join(",", document.RootElement.EnumerateArray().Select(f => f.GetProperty("flightNumber").GetString()));
        }

        Assert.Equal("100,200", await NumbersAsync(agent, ""));
        Assert.Equal("100,200,400", await NumbersAsync(agent, "?includeAll=true"));
        Assert.Equal("100", await NumbersAsync(agent, "?airlineCode=tk"));
        var today = DateOnly.FromDateTime(now);
        Assert.Equal("500", await NumbersAsync(agent, $"?from={today.AddDays(9):yyyy-MM-dd}&to={today.AddDays(11):yyyy-MM-dd}"));
        var iata = DateOnly.FromDateTime(now).ToString("ddMMM", System.Globalization.CultureInfo.InvariantCulture).ToUpperInvariant();
        Assert.StartsWith("100", await NumbersAsync(agent, $"?flightIataDate={iata}"));
        Assert.Equal("", await NumbersAsync(agent, "?flightIataDate=01JAN1"));

        var one = await agent.GetStringAsync($"{route}/{ids["100"]}", Ct);
        Assert.Contains("\"flightNumber\":\"100\"", one);
        Assert.Equal(HttpStatusCode.NotFound, (await agent.GetAsync($"{route}/{ids["300"]}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await airport.GetAsync($"{route}/{ids["300"]}", Ct)).StatusCode);
    }
}
