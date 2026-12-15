using Aero.Flight.Web.Shared;

namespace Aero.Flight.Tests;

public class CodeSelectFilterTests
{
    private static readonly CodeSelectOption[] _statuses =
    [
        new("SCH", "SCH — Scheduled"),
        new("BRD", "BRD — Boarding"),
        new("DEP", "DEP — Departed"),
        new("DLY", "DLY — Delayed"),
    ];

    private static string[] Codes(string? search) =>
        [.. CodeSelectFilter.Apply(_statuses, search).Select(o => o.Code)];

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void No_search_text_keeps_every_option_in_order(string? search) =>
        Assert.Equal(["SCH", "BRD", "DEP", "DLY"], Codes(search));

    [Theory]
    [InlineData("brd", "BRD")]
    [InlineData(" Boar ", "BRD")]
    [InlineData("parted", "DEP")]
    public void Matches_code_or_name_ignoring_case(string search, string expected) =>
        Assert.Equal([expected], Codes(search));

    [Fact]
    public void Code_matches_come_before_name_only_matches() =>
        Assert.Equal(["DEP", "DLY", "SCH", "BRD"], Codes("d"));

    [Fact]
    public void Unknown_text_matches_nothing() =>
        Assert.Empty(Codes("zzz"));

    [Theory]
    [InlineData("T1 — International Terminal 1", "T1 — International Terminal 1", null)]
    [InlineData(" t1 — international terminal 1 ", "T1 — International Terminal 1", null)]
    [InlineData("T2", "T1 — International Terminal 1", "T2")]
    [InlineData("T1 — International Terminal", "T1 — International Terminal 1", "T1 — International Terminal")]
    [InlineData("", "", null)]
    public void The_text_of_the_current_value_is_not_a_search(string text, string current, string? expected) =>
        Assert.Equal(expected, CodeSelectFilter.SearchOf(text, current));

    [Fact]
    public void An_opened_box_lists_every_option_until_the_user_types()
    {
        var terminals = new CodeSelectOption[] { new("D", "D — Domestic Terminal"), new("T1", "T1 — International Terminal 1"), new("T2", "T2 — International Terminal 2") };

        Assert.Equal(["D", "T1", "T2"], CodeSelectFilter.Apply(terminals, CodeSelectFilter.SearchOf("T1 — International Terminal 1", "T1 — International Terminal 1")).Select(o => o.Code));
        Assert.Equal(["T2"], CodeSelectFilter.Apply(terminals, CodeSelectFilter.SearchOf("T2", "T1 — International Terminal 1")).Select(o => o.Code));
    }
}
