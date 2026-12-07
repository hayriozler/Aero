using Aero.Fids.Application.Settings;
using Aero.Fids.Domain.Flights;
using Aero.Fids.Domain.Settings;
using Aero.Shared.Domain;

namespace Aero.Fids.Tests;

public class FlightRemarksTests
{
    private static FidsFlight Flight(
        string type = FlightTypes.Departure, string status = InternalFlightStatuses.Scheduled,
        bool late = false, params FidsResource[] resources)
    {
        var scheduled = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        return new FidsFlight(
            1, type, [new FidsFlightDesignator("TK", "1")], new DateOnly(2026, 12, 2), status, scheduled, "10:00",
            late ? scheduled.AddMinutes(30) : null, late ? "10:30" : null, null, "IST", resources);
    }

    private static FidsResource Open(string kind) => new(kind, "1", InternalResourceStatuses.Open, null);

    [Fact]
    public void A_cancelled_flight_is_an_alert_on_every_screen()
    {
        var f = Flight(status: InternalFlightStatuses.Cancelled);
        Assert.Equal(new FlightRemark(RemarkCodes.Cancelled, RemarkTone.Alert), FlightRemarks.ForList(f));
        Assert.Equal(new FlightRemark(RemarkCodes.Cancelled, RemarkTone.Alert), FlightRemarks.ForGate(f, null));
        Assert.Equal(new FlightRemark(RemarkCodes.Cancelled, RemarkTone.Alert), FlightRemarks.ForBelt(f, null));
    }

    [Fact]
    public void A_late_departure_says_delayed_with_the_new_time()
    {
        var remark = FlightRemarks.ForList(Flight(late: true));
        Assert.Equal(new FlightRemark(RemarkCodes.Delayed, RemarkTone.Alert, "10:30"), remark);
    }

    [Fact]
    public void A_departure_with_nothing_to_say_has_no_remark()
        => Assert.Null(FlightRemarks.ForList(Flight()));

    [Fact]
    public void An_open_gate_beats_an_open_counter_on_the_list()
    {
        var f = Flight(resources: [Open(ResourceKinds.Counter), Open(ResourceKinds.Gate)]);
        Assert.Equal(RemarkCodes.GoToGate, FlightRemarks.ForList(f)!.Code);
    }

    [Fact]
    public void A_landed_arrival_with_an_open_belt_says_baggage_on_the_belt()
    {
        var f = Flight(FlightTypes.Arrival, InternalFlightStatuses.Landed, resources: [Open(ResourceKinds.Belt)]);
        Assert.Equal(new FlightRemark(RemarkCodes.BaggageOnBelt, RemarkTone.Ok), FlightRemarks.ForList(f));
    }

    [Theory]
    [InlineData(FlightTypes.Arrival, InternalResourceStatuses.Open, RemarkCodes.BaggageOnBelt)]
    [InlineData(FlightTypes.Departure, InternalResourceStatuses.Open, RemarkCodes.BeltOpen)]
    [InlineData(FlightTypes.Arrival, InternalResourceStatuses.Closed, RemarkCodes.BeltClosed)]
    [InlineData(FlightTypes.Arrival, null, RemarkCodes.Expected)]
    public void A_belt_screen_follows_the_belt_before_the_flight_time(string type, string? beltStatus, string code)
        => Assert.Equal(code, FlightRemarks.ForBelt(Flight(type), beltStatus).Code);

    [Fact]
    public void A_landed_arrival_without_belt_status_says_landed_on_the_belt_screen()
        => Assert.Equal(RemarkCodes.Landed, FlightRemarks.ForBelt(Flight(FlightTypes.Arrival, InternalFlightStatuses.Landed), null).Code);

    [Fact]
    public void A_gate_screen_shows_gate_open_only_when_the_gate_is_open()
    {
        Assert.Equal(RemarkCodes.GateOpen, FlightRemarks.ForGate(Flight(), InternalResourceStatuses.Open).Code);
        Assert.Equal(RemarkCodes.Scheduled, FlightRemarks.ForGate(Flight(), null).Code);
    }
}

public class RemarkColorsTests
{
    [Theory]
    [InlineData("#fff", true)]
    [InlineData("#0F7A3D", true)]
    [InlineData("red", false)]
    [InlineData("#12345", false)]
    [InlineData("#fff; background:url(x)", false)]
    [InlineData(null, false)]
    public void Only_hex_colours_are_accepted(string? color, bool valid)
        => Assert.Equal(valid, RemarkColors.IsValid(color));

    [Fact]
    public void Saved_colours_are_laid_over_the_defaults_and_bad_ones_are_ignored()
    {
        var colors = RemarkStyleReader.Merge("""{"warn":"#ff8800","alert":"javascript:x","bogus":"#000"}""");
        Assert.Equal("#ff8800", colors["warn"]);
        Assert.Equal(RemarkColors.Defaults["alert"], colors["alert"]);
        Assert.False(colors.ContainsKey("bogus"));
    }

    [Fact]
    public void A_damaged_setting_falls_back_to_the_defaults()
        => Assert.Equal(RemarkColors.Defaults, RemarkStyleReader.Merge("{not json"));
}

public class ScreenTextsTests
{
    [Fact]
    public void Every_remark_code_has_a_default_text()
    {
        var codes = typeof(RemarkCodes).GetFields().Select(f => (string)f.GetRawConstantValue()!);
        Assert.All(codes, c => Assert.True(ScreenTexts.IsKnown(c), c));
    }

    [Fact]
    public void Keys_are_unique()
        => Assert.Equal(ScreenTexts.All.Count, ScreenTexts.All.Select(t => t.Key).Distinct().Count());

    [Fact]
    public void English_is_the_base_and_is_complete()
    {
        var english = ScreenTexts.For("en");
        Assert.Equal(ScreenTexts.All.Count, english.Count);
        Assert.Equal("Delayed {time}", english["DELAYED"]);
    }

    [Fact]
    public void Turkish_has_every_key_with_the_same_placeholders()
    {
        var english = ScreenTexts.For("en");
        var turkish = ScreenTexts.For("tr");
        // Words like "Check-in" are the same in both languages, but almost every text has its own Turkish wording.
        Assert.True(english.Count(pair => pair.Value != turkish[pair.Key]) >= english.Count - 3);
        Assert.All(english, pair =>
        {
            foreach (var placeholder in new[] { "{time}", "{flight}", "{place}" })
                Assert.Equal(pair.Value.Contains(placeholder), turkish[pair.Key].Contains(placeholder));
        });
        Assert.Equal("Gecikmeli {time}", turkish["DELAYED"]);
    }

    [Theory]
    [InlineData("tr", "tr")]
    [InlineData("TR", "tr")]
    [InlineData("tr-TR", "tr")]
    [InlineData("en_GB", "en")]
    [InlineData("de", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void A_language_code_is_matched_to_a_supported_language(string? code, string? expected)
        => Assert.Equal(expected, ScreenTexts.NormalizeLanguage(code));

    [Fact]
    public void An_unknown_language_shows_English()
        => Assert.Equal(ScreenTexts.For("en"), ScreenTexts.For("de"));
}
