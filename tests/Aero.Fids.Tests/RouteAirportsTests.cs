using System.IO.Compression;
using System.Text.Json;
using Aero.Fids.Application.FieldMappings;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Application.Statuses;
using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.Flights;
using Aero.Fids.Domain.ReferenceData;
using Aero.Fids.Domain.Settings;
using Aero.Fids.Web.Boards;
using Aero.Fids.Web.ScreenDesigns;
using Aero.Shared.Domain;
using Microsoft.Extensions.FileProviders;

namespace Aero.Fids.Tests;

// A flight with more than one route airport: the codes in the order the flight passes them, the names, what screens receive,
// and the downloadable design that shows them one after another.
public class RouteAirportsTests
{
    private static readonly TenantReferenceData _reference = new(
        [new AirportInfo("LYS", "LYS", "LFLL", "Lyon Saint-Exupery", "Lyon", "FR"), new AirportInfo("BCN", "BCN", "LEBL", "Barcelona El Prat", null, "ES")],
        [], [new CountryInfo("FR", "France"), new CountryInfo("ES", "Spain")], [],
        new Dictionary<string, IReadOnlyList<ResourceInfo>>());

    private static FidsFlight Flight(string type, string route, string? via) =>
        Flights.Make(1, type) with { RouteAirportCode = route, RouteViaAirportCode = via };

    [Fact]
    public void A_departure_goes_through_the_next_airport_and_then_the_final_destination()
    {
        Assert.Equal(["LYS", "BCN"], Flight(FlightTypes.Departure, "BCN", "LYS").RouteCodes());
    }

    [Fact]
    public void An_arrival_goes_through_the_origin_and_then_the_airport_before()
    {
        Assert.Equal(["BCN", "LYS"], Flight(FlightTypes.Arrival, "BCN", "LYS").RouteCodes());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("bcn")]
    public void A_direct_flight_has_one_airport(string? via)
    {
        Assert.Equal(["BCN"], Flight(FlightTypes.Departure, "BCN", via).RouteCodes());
    }

    [Fact]
    public void Enriching_gives_every_airport_its_name_and_country_and_keeps_the_old_fields_on_the_final_airport()
    {
        var flight = _reference.Enrich(Flight(FlightTypes.Departure, "BCN", "LYS"));

        Assert.Equal(
            [new FidsRouteAirport("LYS", "Lyon", "France"), new FidsRouteAirport("BCN", "Barcelona El Prat", "Spain")],
            flight.RouteAirports);
        Assert.Equal("BCN", flight.RouteAirportCode);
        Assert.Equal("Barcelona El Prat", flight.RouteAirportName);
        Assert.Equal("Spain", flight.RouteCountryName);
    }

    [Fact]
    public void An_unknown_airport_stays_in_the_route_with_its_code_only()
    {
        var flight = _reference.Enrich(Flight(FlightTypes.Arrival, "BCN", "XXX"));

        Assert.Equal(new FidsRouteAirport("XXX", null, null), flight.RouteAirports![1]);
    }

    [Fact]
    public void Screens_get_the_airports_only_when_there_are_more_than_one()
    {
        var via = _reference.Enrich(Flight(FlightTypes.Departure, "BCN", "LYS"));
        var direct = _reference.Enrich(Flight(FlightTypes.Departure, "BCN", null));

        Assert.Equal(2, ScreenFlights.From(via).RouteAirports!.Count);
        Assert.Null(ScreenFlights.From(direct).RouteAirports);
        // Screens get the message with empty fields left out (AddJsonProtocol in Program.cs).
        var sent = new JsonSerializerOptions(JsonSerializerOptions.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
        Assert.DoesNotContain("routeAirports", JsonSerializer.Serialize(ScreenFlights.From(direct), sent), StringComparison.Ordinal);
    }

    [Fact]
    public void The_old_route_fields_are_still_sent_next_to_the_list()
    {
        var json = JsonSerializer.Serialize(
            ScreenFlights.From(_reference.Enrich(Flight(FlightTypes.Departure, "BCN", "LYS"))), JsonSerializerOptions.Web);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal("BCN", root.GetProperty("routeAirportCode").GetString());
        Assert.Equal("Spain", root.GetProperty("routeCountryName").GetString());
        Assert.Equal("LYS", root.GetProperty("routeAirports")[0].GetProperty("code").GetString());
    }

    [Fact]
    public void Gate_belt_counter_and_spot_items_carry_the_airports()
    {
        var flight = _reference.Enrich(Flight(FlightTypes.Departure, "BCN", "LYS")) with
        {
            Resources =
            [
                new FidsResource(ResourceKinds.Gate, "D5", null, null), new FidsResource(ResourceKinds.Belt, "B1", null, null),
                new FidsResource(ResourceKinds.Counter, "11", null, null), new FidsResource(ResourceKinds.Spot, "S1", null, null),
            ],
        };

        var items = new[] { (ResourceKinds.Gate, "D5"), (ResourceKinds.Belt, "B1"), (ResourceKinds.Counter, "11"), (ResourceKinds.Spot, "S1") }
            .Select(r => ResourceDatasetProjector.ProjectOne(flight, r.Item1, r.Item2, (_, _) => true)!)
            .Select(item => JsonSerializer.SerializeToElement(item, item.GetType(), JsonSerializerOptions.Web))
            .ToList();

        Assert.All(items, item => Assert.Equal(2, item.GetProperty("routeAirports").GetArrayLength()));
    }

    [Fact]
    public void A_message_carries_the_second_airport_through_its_own_field_mapping()
    {
        var mapper = FlightFieldMapper.Build(
        [
            FieldMapping.Create(FidsFlightFields.FlightId, null, "id"),
            FieldMapping.Create(FidsFlightFields.FlightType, null, "type"),
            FieldMapping.Create(FidsFlightFields.RouteAirportCode, "Departure", "flight.destinationAirportCode"),
            FieldMapping.Create(FidsFlightFields.RouteViaAirportCode, "Departure", "flight.nextAirportCode"),
        ]);
        using var doc = JsonDocument.Parse("""{"id":5,"type":"Departure","flight":{"destinationAirportCode":"BCN","nextAirportCode":"LYS"}}""");

        var flight = mapper.Map(doc.RootElement, StatusMapper.Build([]))!;

        Assert.Equal(["LYS", "BCN"], flight.RouteCodes());
    }

    [Theory]
    [InlineData("3", 3)]
    [InlineData("10", 10)]
    [InlineData(null, 3)]
    [InlineData("0", 3)]
    [InlineData("1", 3)]
    [InlineData("61", 3)]
    [InlineData("many", 3)]
    public void The_interval_is_3_seconds_unless_a_valid_one_is_saved(string? saved, int expected)
    {
        Assert.Equal(expected, RouteRotation.Parse(saved));
    }

    [Fact]
    public void The_interval_has_a_minimum_of_2_and_a_maximum_of_60()
    {
        Assert.False(RouteRotation.IsValid(1));
        Assert.True(RouteRotation.IsValid(2));
        Assert.True(RouteRotation.IsValid(60));
        Assert.False(RouteRotation.IsValid(61));
        Assert.Equal(3, new Aero.Fids.Domain.Boards.DisplayInfo("n", "t", null, null, null, null, 1, "UTC", 0, null, null).RouteRotationSeconds);
    }

    // The download: the design's own files, the kit, and the SDK copy, built the way the endpoint builds it.
    private static Dictionary<string, byte[]> Download(string screenType)
    {
        var web = Path.Combine(RepositoryRoot.Path, "src/Fids/Aero.Fids.Web");
        var designs = new FileBaseScreenDesigns(Path.Combine(web, "BaseScreenDesigns"));
        var kit = new ScreenDesignKit(Path.Combine(web, "ScreenDesignKit"), new PhysicalFileProvider(Path.Combine(web, "wwwroot")));
        var key = designs.ForScreenType(screenType)!.Key;

        using var zip = new ZipArchive(new MemoryStream(kit.Zip(designs.GetFiles(key), screenType)));
        return zip.Entries.Where(e => e.Length > 0).ToDictionary(e => e.FullName, e =>
        {
            using var stream = e.Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        });
    }

    private static string Text(Dictionary<string, byte[]> files, string path) => System.Text.Encoding.UTF8.GetString(files[path]);

    [Theory]
    [InlineData(DisplayClientTypes.DepartureFlightList, "departures.json")]
    [InlineData(DisplayClientTypes.ArrivalFlightList, "arrivals.json")]
    [InlineData(DisplayClientTypes.Counter, "counter.json")]
    [InlineData(DisplayClientTypes.Gate, "gate.json")]
    [InlineData(DisplayClientTypes.ArrivalBelt, "belt.json")]
    public void The_download_rotates_and_its_sample_data_has_a_flight_with_several_airports(string screenType, string sample)
    {
        var files = Download(screenType);

        Assert.Contains("routeRotation", Text(files, "fids-screen.js"));
        Assert.Contains("data-route", Text(files, "fids-screen.js"));
        Assert.Contains("[data-route]", Text(files, "fids-screen.css"));
        Assert.Equal(
            File.ReadAllBytes(Path.Combine(RepositoryRoot.Path, "src/Fids/Aero.Fids.Web/wwwroot/sdk/v1/fids-client.js")),
            files["sdk/v1/fids-client.js"]);
        Assert.Contains("routeRotation", Text(files, "sdk/v1/fids-client.js"));

        using var data = JsonDocument.Parse(files["sample-data/" + sample]);
        var airports = data.RootElement.GetProperty("items").EnumerateArray()
            .Where(i => i.TryGetProperty("routeAirports", out _))
            .Select(i => i.GetProperty("routeAirports"))
            .ToList();
        Assert.NotEmpty(airports);
        Assert.All(airports, list => Assert.True(list.GetArrayLength() > 1));
        Assert.All(airports.SelectMany(a => a.EnumerateArray()), a => Assert.False(string.IsNullOrEmpty(a.GetProperty("name").GetString())));
    }

    [Theory]
    [InlineData(DisplayClientTypes.DepartureFlightList, "departures.json")]
    [InlineData(DisplayClientTypes.ArrivalFlightList, "arrivals.json")]
    [InlineData(DisplayClientTypes.Counter, "counter.json")]
    [InlineData(DisplayClientTypes.Gate, "gate.json")]
    [InlineData(DisplayClientTypes.ArrivalBelt, "belt.json")]
    public void The_download_rotates_code_shares_and_its_sample_data_has_them(string screenType, string sample)
    {
        var files = Download(screenType);

        Assert.Contains("data-share", Text(files, "fids-screen.js"));
        Assert.Contains("FidsClient.designatorAt", Text(files, "fids-screen.js"));
        Assert.Contains("[data-share]", Text(files, "fids-screen.css"));
        Assert.Contains("designatorAt", Text(files, "sdk/v1/fids-client.js"));
        Assert.Contains("FidsClient.designatorAt", Text(files, "README.md"));

        using var data = JsonDocument.Parse(files["sample-data/" + sample]);
        var designators = data.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("designators")).ToList();
        Assert.Contains(designators, list => list.GetArrayLength() > 1);
        Assert.All(designators.SelectMany(l => l.EnumerateArray()), d => Assert.False(string.IsNullOrEmpty(d.GetProperty("airlineName").GetString())));
    }

    [Fact]
    public void The_download_documents_the_airports_the_helpers_and_the_setting()
    {
        var readme = Text(Download(DisplayClientTypes.DepartureFlightList), "README.md");

        Assert.Contains("`routeAirports`", readme);
        Assert.Contains("FidsClient.routeAirportAt", readme);
        Assert.Contains("FidsClient.routeRotation", readme);
        Assert.Contains("`routeRotationSeconds`", readme);
    }
}
