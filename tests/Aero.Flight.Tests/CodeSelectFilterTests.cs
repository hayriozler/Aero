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
}
