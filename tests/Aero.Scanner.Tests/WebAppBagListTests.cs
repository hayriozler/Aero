using Aero.Scanner.Api.Endpoints;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Tests.TextMessageParser;
using Aero.Scanner.Tests.Tracking;
using Aero.Scanner.WebApp.Services;
using Aero.TextMessageParser.Contracts.Responses;
using CompanyType = Aero.Scanner.Domain.Enums.CompanyType;
using SystemDefinedRoles = Aero.Scanner.Contracts.Consts.SystemDefinedRoles;

namespace Aero.Scanner.Tests;

/// <summary>The bag list client of the Scanning page against the real route (PostgreSQL, Docker).</summary>
// Alone: these save through the audit interceptor, see ScannerInboxCollection.
[Trait("Kind", "Postgres")]
[Collection(nameof(ScannerInboxTests))]
public class WebAppBagListTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private const string _tag = "0220123456";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(DisplayName = "The Scanning page gets the bags of the flight it asks for, and an error instead of an empty list")]
    public async Task Bag_list_of_a_flight()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        var received = new DateTime(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc);
        var day = new DateOnly(2026, 11, 12);
        int flightId;
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            db.CompanySet.Add(Company.Create("CLB", "Celebi", CompanyType.HandlingAgent));
            var flight = DepartureFlight.Create("D1", "TK", "400", "JFK", "JFK", received.AddHours(6), day, null);
            flight.SetHandlingCompany("CLB");
            db.DepartureFlightSet.Add(flight);
            await db.SaveChangesAsync(Ct);
            flightId = flight.Id;
        }
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            await ScannerPostgresFixture.Applier(db).ApplyBagEventAsync(new ParsedMessageResponse(1, 1, "BSM", null, 'L', "AYT", "TK",
                "TK0400", "12NOV", "JFK", true, true, null, [_tag], [],
                new ParsedPassengerResponse('C', "DOE/JOHN", "001", "123", 'Y', null, "12A"), null, received, FlightDay: day), Ct);
        }

        await using var app = await TrackingApiHost.StartAsync(cs, app => app.MapDepartureBagEndpoints());
        using var ramp = TrackingApiHost.Client(app, SystemDefinedRoles.RamSupervisor, "CLB");
        var client = new DepartureBagApiClient(ramp);
        var (bags, error) = await client.GetBagsForFlightAsync(flightId, Ct);
        Assert.Null(error);
        var bag = Assert.Single(bags);
        Assert.Equal((_tag, "TK", "400", "DOE/JOHN"), (bag.TagNumber, bag.AirlineCode, bag.FlightNumber, bag.PassengerName));

        using var nobody = TrackingApiHost.Client(app, null);
        var (none, refused) = await new DepartureBagApiClient(nobody).GetBagsForFlightAsync(flightId, Ct);
        Assert.Empty(none);
        Assert.NotNull(refused);
    }
}
