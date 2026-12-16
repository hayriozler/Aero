using Aero.Fids.Application.FieldMappings;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Application.Statuses;
using Aero.Fids.Domain.Flights;
using Aero.Fids.Domain.ReferenceData;
using Aero.Shared.Domain;
using System.Text.Json;

namespace Aero.Fids.Tests;

public class CodeShareTests
{
    private static readonly FlightFieldMapper _mapper = FlightFieldMapper.Build(
    [
        FieldMapping.Create(FidsFlightFields.FlightId, null, "flight.id"),
        FieldMapping.Create(FidsFlightFields.FlightType, null, "flightType"),
        FieldMapping.Create(FidsFlightFields.DesignatorAirlineCodes, null, "flight.airlineCode"),
        FieldMapping.Create(FidsFlightFields.DesignatorFlightNumbers, null, "flight.flightNumber"),
        FieldMapping.Create(FidsFlightFields.CodeShareAirlineCodes, null, "flight.codeShares[].airlineCode"),
        FieldMapping.Create(FidsFlightFields.CodeShareFlightNumbers, null, "flight.codeShares[].flightNumber"),
    ]);

    private static FidsFlight Map(string flight)
    {
        using var doc = JsonDocument.Parse("""{"flightType":"Departure","flight":""" + flight + "}");
        return _mapper.Map(doc.RootElement, StatusMapper.Build([]))!;
    }

    [Fact]
    public void A_live_event_gives_the_operating_designator_first_and_then_the_code_shares()
    {
        var flight = Map("""{"id":1,"airlineCode":"KL","flightNumber":"1001","codeShares":[{"airlineCode":"DL","flightNumber":"9431"},{"airlineCode":"AF","flightNumber":"12"}]}""");

        Assert.Equal([new("KL", "1001"), new("DL", "9431"), new("AF", "12")], flight.Designators);
    }

    [Theory]
    [InlineData("""{"id":1,"airlineCode":"KL","flightNumber":"1001","codeShares":[]}""")]
    [InlineData("""{"id":1,"airlineCode":"KL","flightNumber":"1001"}""")]
    public void A_flight_without_code_shares_has_one_designator(string json)
    {
        Assert.Equal([new("KL", "1001")], Map(json).Designators);
    }

    [Fact]
    public void Every_designator_gets_its_own_airline_name_and_the_flight_keeps_the_operating_one()
    {
        var reference = new TenantReferenceData(
            [], [new AirlineInfo("KLM", "KL", "KLM", "Royal Dutch Airlines", "KLM"), new AirlineInfo("DAL", "DL", "DAL", "Delta Air Lines", null)],
            [], [], new Dictionary<string, IReadOnlyList<ResourceInfo>>());
        var flight = reference.Enrich(Flights.Make(1, FlightTypes.Departure) with
        {
            Designators = [new("KL", "1001"), new("DL", "9431"), new("ZZ", "1")],
        });

        Assert.Equal(["KLM", "Delta Air Lines", null], flight.Designators.Select(d => d.AirlineName));
        Assert.Equal("KLM", flight.AirlineName);
        Assert.Same(flight.Designators, reference.Enrich(flight).Designators);
    }
}
