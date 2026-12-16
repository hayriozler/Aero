using Aero.Flight.Application.Rules;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Rules;

namespace Aero.Flight.Tests;

public class RuleCounterConditionTests
{
    private static readonly FlightRuleFieldCatalog _catalog = new();

    [Theory]
    [InlineData("Gates")]
    [InlineData("Counters")]
    public void The_field_is_offered_with_any_direction_triggers(string key)
    {
        var triggers = _catalog.Find(key)!.Triggers;

        Assert.Contains(RuleTrigger.FlightCreated, triggers);
        Assert.Contains(RuleTrigger.FlightUpdated, triggers);
        Assert.Contains(RuleTrigger.DepartureUpdated, triggers);
    }

    [Theory]
    [InlineData(ConditionOperator.NotEquals, "A1")]
    [InlineData(ConditionOperator.IsNull, null)]
    public void A_counter_condition_matches_departures_and_never_arrivals(ConditionOperator op, string? value)
    {
        var rule = Rule.Create("r", null, [RuleTrigger.FlightUpdated], isEnabled: true, stopOnMatch: false);
        rule.AddConditionGroup(ConditionLogicalOperator.And).AddCondition("Counters", op, value);
        rule.AddAction(RuleActionType.SetField, "Comment", "matched", null, 0);
        var std = new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
        var departure = DepartureFlight.Create("TK", "101", std, "LHR", "I");
        var arrival = ArrivalFlight.Create("TK", "102", std, "LHR", "I");
        var defaults = new ResourceDefaults(new Dictionary<string, string>(), new Dictionary<string, string?>());

        RuleEvaluator.Apply([rule], departure, _catalog, defaults);
        RuleEvaluator.Apply([rule], arrival, _catalog, defaults);

        Assert.Equal("matched", departure.Comment);
        Assert.Null(arrival.Comment);
    }
}
