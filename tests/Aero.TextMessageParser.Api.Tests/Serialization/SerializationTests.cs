using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Api.Tests.Infrastructure;
using System.Text.Json;

namespace Aero.TextMessageParser.Api.Tests.Serialization;

public class SerializationTests
{
    private readonly static JsonSerializerOptions _jsonSerializerOptions = new(JsonSerializerDefaults.Web);
    private static readonly List<OnwardFlightDto> _onwards =
        [new("LH", "401", "13NOV", "MUC", 'Y'), new("EW", "9021", "14NOV", "BER", 'C')];

    private static readonly string[] _expected = ["LH", "401", "13NOV", "MUC", "EW", "9021", "14NOV", "BER"];


    public static TheoryData<string> OptionNames => ["default", "web"];

    private static JsonSerializerOptions OptionsFor(string name) =>
        name == "web" ? _jsonSerializerOptions : new JsonSerializerOptions();

    private static void AssertAllPresent(string json, string kind)
    {
        var missing = _expected.Where(e => !json.Contains(e)).ToList();
        Check.True(missing.Count == 0,
            $"{kind}: onward flights serialized as {json}. Missing: {string.Join(", ", missing)}. ValueTuple members are public FIELDS and System.Text.Json (also under HttpClient.PostAsJsonAsync) ignores fields by default, so every onward becomes {{}}. Use a record/class for onwards or IncludeFields.");
    }

    [Theory(DisplayName = "Bug 10: DepartureBagDto serializes every onward flight (airline, number, date, destination)")]
    [Trait("Bug", "10")]
    [MemberData(nameof(OptionNames))]
    public void Request_onwards_are_serialized(string options)
    {
        var dto = new DepartureBagDto(1, null, true, true, 'L', "FRA", "LH", "400", "12NOV", "JFK",
            true, ["0220123456"], _onwards, 'B', "JOHN DOE", null, "001", 'Y', "12A");
        AssertAllPresent(JsonSerializer.Serialize(dto, OptionsFor(options)), "DepartureBagDto");
    }

    [Theory(DisplayName = "Bug 10: DepartureBagDto serializes every onward flight (airline, number, date, destination)")]
    [Trait("Bug", "10")]
    [MemberData(nameof(OptionNames))]
    public void Chg_onwards_are_serialized(string options)
    {
        var dto = new DepartureBagDto(1, null, true, true, 'L', "FRA", "LH", "400", "12NOV", "JFK",
            true, ["0220123456"], _onwards, 'B', "JOHN DOE", null, "001", 'Y', "12A");
        AssertAllPresent(JsonSerializer.Serialize(dto, OptionsFor(options)), "DepartureBagDto");
    }

    [Fact(DisplayName = "Baseline: scalar properties and bag tags of the request DTO serialize")]
    [Trait("Kind", "Baseline")]
    public void Scalars_are_serialized()
    {
        var dto = new DepartureBagDto(1, null, true, true, 'L', "FRA", "LH", "400", "12NOV", "JFK",
            true, ["0220123456"], [], 'B', "JOHN DOE", null, "001", 'Y', "12A");
        var json = JsonSerializer.Serialize(dto, _jsonSerializerOptions);
        Check.True(json.Contains("0220123456") && json.Contains("JOHN DOE") && json.Contains("\"flightNumber\":\"400\""), "Got " + json);
    }
}
