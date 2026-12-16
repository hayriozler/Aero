using Aero.Flight.Application.Rules;
using Aero.Flight.Domain.Rules;
using Aero.Flight.Web.Shared;

namespace Aero.Flight.Tests;

public class RuleValueListsTests
{
    // Numbers, free text and yes/no fields (picked from fixed values, not from a lookup table).
    private static readonly string[] _withoutList =
    [
        "FlightNumber", "PaxTotal", "PaxTransit", "PaxAssistanceRequired", "Pax1", "Pax2", "Pax3", "CrewNumber", "CrewCockpit",
        "BaggageWeight", "BaggageTotal", "CargoWeight", "MailWeight", "TotalWeight", "EquipmentWeight", "CabinLuggage",
        FlightRuleFieldCatalog.StatusKey, "IsGeneralAviation", "CallSign", "Comment", "ValidationError",
        "RequiredCounters", "RequiredBelts", "RequiredGates", "RequiredParkPositions"
    ];

    private static readonly string[] _bothDirections = [nameof(RuleTrigger.FlightCreated)];

    [Fact]
    public void Every_field_of_the_catalog_has_a_list_or_is_known_to_be_typed()
    {
        var typed = new FlightRuleFieldCatalog().Fields.Where(f => RuleValueLists.For(f.Key, _bothDirections).Count == 0).Select(f => f.Key);

        Assert.Equal(_withoutList.Order(), typed.Order());
    }

    [Theory]
    [InlineData(nameof(RuleTrigger.DepartureUpdated), "departurebelts")]
    [InlineData(nameof(RuleTrigger.ArrivalUpdated), "arrivalbelts")]
    [InlineData(nameof(RuleTrigger.FlightUpdated), "departurebelts,arrivalbelts")]
    public void Belts_come_from_the_table_of_the_direction_of_the_triggers(string trigger, string lists) =>
        Assert.Equal(lists, string.Join(",", RuleValueLists.For("Belts", [trigger])));

    [Theory]
    [InlineData("AirlineCode", "Equals", true)]
    [InlineData("AirlineCode", "NotEquals", true)]
    [InlineData("AirlineCode", "In", true)]
    [InlineData("AirlineCode", "StartsWith", false)]
    [InlineData("AirlineCode", "Contains", false)]
    [InlineData("AirlineCode", "GreaterThan", false)]
    [InlineData("Gates", "Contains", true)]
    [InlineData("Gates", "StartsWith", false)]
    public void Whole_values_are_picked_and_parts_are_typed(string field, string @operator, bool picks) =>
        Assert.Equal(picks, RuleValueLists.Picks(field, @operator));
}
