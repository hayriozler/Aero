using Aero.Fids.Application;
using Aero.Fids.Application.Flights;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.Flights;
using Aero.Fids.Domain.ReferenceData;
using System.Text.Json;

namespace Aero.Fids.Tests;

public class ReferenceDataTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);

    private static TenantReferenceData Data() => new(
        [new AirportInfo("ESB", "ESB", "LTAC", "Esenboga", "Ankara", "TR"), new AirportInfo("LTFM", "IST", "LTFM", "Istanbul Airport", null, "TR")],
        [new AirlineInfo("TK", "TK", "THY", "TURKISH AIRLINES", "Turkish Airlines")],
        [new CountryInfo("TR", "Türkiye")],
        [new TerminalInfo("T1", "International Terminal 1")],
        new Dictionary<string, IReadOnlyList<ResourceInfo>> { [DisplayClientTypes.Gate] = [new ResourceInfo("08", "T1", "T1 Bridge")] });

    // The shape Flight publishes: the response record serialized with default (PascalCase) names.
    private static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);

    [Fact]
    public void A_flight_gets_the_display_name_of_its_airport_its_country_and_its_airline()
    {
        var flight = Data().Enrich(Flights.Make(1) with { RouteAirportCode = "ESB" });

        Assert.Equal("Ankara", flight.RouteAirportName);
        Assert.Equal("Türkiye", flight.RouteCountryName);
        Assert.Equal("Turkish Airlines", flight.AirlineName);
    }

    [Fact]
    public void An_airport_is_found_by_its_IATA_code_and_falls_back_to_its_name_without_a_display_name()
    {
        var flight = Data().Enrich(Flights.Make(1) with { RouteAirportCode = "IST" });

        Assert.Equal("Istanbul Airport", flight.RouteAirportName);
    }

    [Fact]
    public void An_unknown_airport_leaves_the_names_empty_so_screens_show_the_code()
    {
        var flight = Data().Enrich(Flights.Make(1) with { RouteAirportCode = "XXX" });

        Assert.Null(flight.RouteAirportName);
        Assert.Null(flight.RouteCountryName);
        Assert.Equal("XXX", flight.RouteAirportCode);
    }

    [Fact]
    public void An_updated_airport_replaces_the_old_record_and_a_deleted_one_disappears()
    {
        var renamed = Data().With(
            ReferenceEntities.Airport, "updated", "ESB",
            Json(new { Code = "ESB", IataCode = "ESB", IcaoCode = "LTAC", Name = "Esenboga", DisplayName = "Ankara Esenboga", CountryCode = "TR", TimezoneCode = (string?)null }));

        Assert.Equal("Ankara Esenboga", renamed.FindAirport("ESB")!.DisplayName);
        Assert.Equal(2, renamed.Airports.Count);

        var deleted = renamed.With(ReferenceEntities.Airport, "deleted", "ESB", null);
        Assert.Null(deleted.FindAirport("ESB"));
        Assert.Null(deleted.FindAirport("LTAC"));
    }

    [Fact]
    public void A_created_gate_is_added_to_the_gates_with_its_terminal()
    {
        var data = Data().With(
            ReferenceEntities.Gate, "created", "09",
            Json(new { Code = "09", GateTypeCode = "T", TerminalCode = "T1", Description = "T1 Bridge", Capacity = 4, HasLoadingBridge = true, HasPca = true }));

        var gate = data.FindResource(DisplayClientTypes.Gate, "09");
        Assert.NotNull(gate);
        Assert.Equal("International Terminal 1", data.FindTerminal(gate.TerminalCode)!.Description);
        Assert.Equal(["08", "09"], data.ResourcesOf(DisplayClientTypes.Gate).Select(g => g.Code).Order());
    }

    [Fact]
    public void A_change_to_an_entity_FIDS_does_not_keep_returns_the_same_snapshot()
    {
        var data = Data();
        Assert.Same(data, data.With("DelayReason", "updated", "11", Json(new { Code = "11" })));
    }

    [Fact]
    public void Refreshing_names_on_the_board_keeps_when_the_status_last_changed()
    {
        var zones = new TenantTimeZones();
        var clock = new FakeClock(_now);
        var store = new FlightBoardStore(clock, zones);
        var landed = Flights.Make(1, status: InternalFlightStatuses.Landed, scheduled: _now) with { RouteAirportCode = "ESB" };
        store.Apply("LTBA", landed);

        clock.Advance(TimeSpan.FromMinutes(40));
        Assert.Equal(1, store.Refresh("LTBA", Data().Enrich));
        Assert.Equal(0, store.Refresh("LTBA", Data().Enrich));
        Assert.Equal("Ankara", store.GetAll("LTBA").Single().RouteAirportName);

        // The landed grace window (45 minutes) still counts from the landing, not from the refresh.
        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Empty(store.GetAll("LTBA"));
    }
}
