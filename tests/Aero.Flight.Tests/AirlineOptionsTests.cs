using System.Text.Json;
using Aero.Flight.Web.Shared;

namespace Aero.Flight.Tests;

public sealed class AirlineOptionsTests
{
    private static readonly IReadOnlyList<AirlineOption> _airlines = AirlineOptions.FromRows(
        JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>("""
            [
              { "code": "AAL", "iataCode": "AA", "icaoCode": "AAL", "name": "American Airlines" },
              { "code": "AAI", "name": "  ", "displayName": null },
              { "code": "ZA", "iataCode": "ZA", "icaoCode": "ZTA", "name": null, "displayName": "Zeta Air" }
            ]
            """)!);

    [Fact]
    public void Label_is_code_and_name_or_just_the_code()
    {
        Assert.Equal(["AAL — American Airlines", "AAI", "ZA — Zeta Air"], _airlines.Select(a => a.Label));
    }

    [Theory]
    [InlineData("american", "AAL")]
    [InlineData("ZETA", "ZA")]
    [InlineData("aai", "AAI")]
    [InlineData("zta", "ZA")]
    public void Search_matches_code_name_and_icao_code_ignoring_case(string search, string expected)
    {
        Assert.Equal([expected], AirlineOptions.Search(_airlines, search));
    }

    [Fact]
    public void Search_without_text_lists_every_airline()
    {
        Assert.Equal(["AAL", "AAI", "ZA"], AirlineOptions.Search(_airlines, ""));
    }
}
