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
              { "code": "TK", "iataCode": "TK", "icaoCode": "THY", "name": null, "displayName": "Turkish Airlines" }
            ]
            """)!);

    [Fact]
    public void Label_is_code_and_name_or_just_the_code()
    {
        Assert.Equal(["AAL — American Airlines", "AAI", "TK — Turkish Airlines"], _airlines.Select(a => a.Label));
    }

    [Theory]
    [InlineData("american", "AAL")]
    [InlineData("TURK", "TK")]
    [InlineData("aai", "AAI")]
    [InlineData("thy", "TK")]
    public void Search_matches_code_name_and_icao_code_ignoring_case(string search, string expected)
    {
        Assert.Equal([expected], AirlineOptions.Search(_airlines, search));
    }

    [Fact]
    public void Search_without_text_lists_every_airline()
    {
        Assert.Equal(["AAL", "AAI", "TK"], AirlineOptions.Search(_airlines, ""));
    }
}
