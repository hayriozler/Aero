using Aero.Fids.Application.FieldMappings;
using Aero.Fids.Application.Statuses;
using Aero.Fids.Domain.Flights;
using Aero.Shared.Domain;
using System.Text.Json;

namespace Aero.Fids.Tests;

public class FlightFieldMapperTests
{
    private static FlightFieldMapper Mapper(params FieldMapping[] extra) => FlightFieldMapper.Build(
    [
        FieldMapping.Create(FidsFlightFields.FlightId, null, "id"),
        FieldMapping.Create(FidsFlightFields.FlightType, null, "type"),
        FieldMapping.Create(FidsFlightFields.DesignatorAirlineCodes, null, "flights[].airline"),
        FieldMapping.Create(FidsFlightFields.DesignatorFlightNumbers, null, "flights[].number"),
        FieldMapping.Create(FidsFlightFields.Gates, null, "gates[].code"),
        FieldMapping.Create(FidsFlightFields.GateStatuses, null, "gates[].status"),
        FieldMapping.Create(FidsFlightFields.Counters, null, "counters[].code"),
        FieldMapping.Create(FidsFlightFields.CounterStatuses, null, "counters[].status"),
        FieldMapping.Create(FidsFlightFields.CounterDisplayCodes, null, "counters[].display"),
        .. extra,
    ]);

    private static readonly StatusMapper _statuses = StatusMapper.Build(
    [
        StatusMapping.Create(StatusMappingDimensions.Gate, null, "OPN", InternalResourceStatuses.Open),
        StatusMapping.Create(StatusMappingDimensions.Counter, null, "OPN", InternalResourceStatuses.Open),
    ]);

    private static readonly StatusMapper _beltStatuses = StatusMapper.Build(
    [
        StatusMapping.Create(StatusMappingDimensions.Belt, "Arrival", "S", InternalResourceStatuses.Open),
        StatusMapping.Create(StatusMappingDimensions.Belt, "Departure", "S", InternalResourceStatuses.Closed),
        StatusMapping.Create(StatusMappingDimensions.Belt, null, "L", InternalResourceStatuses.Open),
        StatusMapping.Create(StatusMappingDimensions.Belt, "Departure", "O", InternalResourceStatuses.Ignore),
    ]);

    private static FidsFlight Map(FlightFieldMapper mapper, string json)
    {
        using var doc = JsonDocument.Parse(json);
        return mapper.Map(doc.RootElement, _statuses)!;
    }

    private static FidsFlight MapBelts(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return Mapper(
            FieldMapping.Create(FidsFlightFields.Belts, null, "belts[].code"),
            FieldMapping.Create(FidsFlightFields.BeltStatuses, null, "belts[].status")).Map(doc.RootElement, _beltStatuses)!;
    }

    [Fact]
    public void A_belt_status_means_what_its_own_flight_type_says()
    {
        var arrival = MapBelts("""{"id":1,"type":"Arrival","belts":[{"code":"B1","status":"S"}]}""");
        var departure = MapBelts("""{"id":2,"type":"Departure","belts":[{"code":"B1","status":"S"}]}""");

        Assert.Equal(InternalResourceStatuses.Open, arrival.Resources.Single().Status);
        Assert.Equal(InternalResourceStatuses.Closed, departure.Resources.Single().Status);
    }

    [Fact]
    public void A_belt_mapping_without_a_flight_type_applies_to_both_kinds()
    {
        var arrival = MapBelts("""{"id":1,"type":"Arrival","belts":[{"code":"B1","status":"L"}]}""");
        var departure = MapBelts("""{"id":2,"type":"Departure","belts":[{"code":"B1","status":"L"}]}""");

        Assert.Equal(InternalResourceStatuses.Open, arrival.Resources.Single().Status);
        Assert.Equal(InternalResourceStatuses.Open, departure.Resources.Single().Status);
    }

    [Fact]
    public void A_resource_whose_status_is_mapped_to_Ignore_is_left_out()
    {
        var departure = MapBelts("""{"id":1,"type":"Departure","belts":[{"code":"B1","status":"O"},{"code":"B2","status":"S"}]}""");

        Assert.Equal(["B2"], departure.Resources.Select(r => r.Code));
    }

    [Fact]
    public void A_null_gate_status_does_not_shift_later_statuses_onto_the_wrong_gate()
    {
        var flight = Map(Mapper(), """
            {"id":1,"type":"Departure","gates":[{"code":"A1","status":null},{"code":"A2","status":"OPN"}]}
            """);

        var a1 = flight.Resources.Single(r => r.Code == "A1");
        var a2 = flight.Resources.Single(r => r.Code == "A2");
        Assert.Null(a1.ExternalStatus);
        Assert.Null(a1.Status);
        Assert.Equal("OPN", a2.ExternalStatus);
        Assert.Equal(InternalResourceStatuses.Open, a2.Status);
    }

    [Fact]
    public void A_null_counter_display_code_does_not_shift_later_display_codes()
    {
        var flight = Map(Mapper(), """
            {"id":1,"type":"Departure","counters":[{"code":"C1","status":"OPN","display":null},{"code":"C2","status":"OPN","display":"D2"}]}
            """);

        Assert.Null(flight.Resources.Single(r => r.Code == "C1").DisplayCode);
        Assert.Equal("D2", flight.Resources.Single(r => r.Code == "C2").DisplayCode);
    }

    [Fact]
    public void A_gate_without_a_code_is_skipped_and_the_others_keep_their_own_status()
    {
        var flight = Map(Mapper(), """
            {"id":1,"type":"Departure","gates":[{"status":"OPN"},{"code":"A2","status":null}]}
            """);

        var gate = Assert.Single(flight.Resources);
        Assert.Equal("A2", gate.Code);
        Assert.Null(gate.ExternalStatus);
    }

    [Fact]
    public void A_null_airline_code_drops_that_designator_instead_of_pairing_the_next_code_with_the_wrong_number()
    {
        var flight = Map(Mapper(), """
            {"id":1,"type":"Arrival","flights":[{"airline":null,"number":"1"},{"airline":"TK","number":"2"}]}
            """);

        var designator = Assert.Single(flight.Designators);
        Assert.Equal("TK", designator.AirlineCode);
        Assert.Equal("2", designator.FlightNumber);
    }

    [Fact]
    public void A_rule_on_an_Arrival_row_does_not_apply_to_Departure()
    {
        var arrivalRule = FieldMapping.Create(FidsFlightFields.GateStatuses, FlightTypes.Arrival, "gates[].status");
        arrivalRule.SetRule(FieldMappingRuleOperators.Eq, "OPN");
        var mapper = Mapper(arrivalRule);

        Assert.True(mapper.IsResourceShown(ResourceKinds.Gate, FlightTypes.Arrival, "OPN"));
        Assert.False(mapper.IsResourceShown(ResourceKinds.Gate, FlightTypes.Arrival, "CLS"));
        Assert.True(mapper.IsResourceShown(ResourceKinds.Gate, FlightTypes.Departure, "CLS"));
    }

    [Fact]
    public void Arrival_and_Departure_rules_for_the_same_target_are_kept_apart()
    {
        var arrival = FieldMapping.Create(FidsFlightFields.GateStatuses, FlightTypes.Arrival, "gates[].status");
        arrival.SetRule(FieldMappingRuleOperators.Eq, "OPN");
        var departure = FieldMapping.Create(FidsFlightFields.GateStatuses, FlightTypes.Departure, "gates[].status");
        departure.SetRule(FieldMappingRuleOperators.Eq, "CLS");
        var mapper = Mapper(arrival, departure);

        Assert.True(mapper.IsResourceShown(ResourceKinds.Gate, FlightTypes.Arrival, "OPN"));
        Assert.False(mapper.IsResourceShown(ResourceKinds.Gate, FlightTypes.Arrival, "CLS"));
        Assert.True(mapper.IsResourceShown(ResourceKinds.Gate, FlightTypes.Departure, "CLS"));
        Assert.False(mapper.IsResourceShown(ResourceKinds.Gate, FlightTypes.Departure, "OPN"));
    }

    [Fact]
    public void A_default_row_rule_is_the_fallback_for_flight_types_without_their_own_rule()
    {
        var fallback = FieldMapping.Create(FidsFlightFields.GateStatuses, null, "gates[].status");
        fallback.SetRule(FieldMappingRuleOperators.Eq, "OPN");
        var departure = FieldMapping.Create(FidsFlightFields.GateStatuses, FlightTypes.Departure, "gates[].status");
        departure.SetRule(FieldMappingRuleOperators.Eq, "CLS");
        var mapper = Mapper(fallback, departure);

        Assert.True(mapper.IsResourceShown(ResourceKinds.Gate, FlightTypes.Arrival, "OPN"));
        Assert.False(mapper.IsResourceShown(ResourceKinds.Gate, FlightTypes.Arrival, "CLS"));
        Assert.True(mapper.IsResourceShown(ResourceKinds.Gate, FlightTypes.Departure, "CLS"));
    }
}
