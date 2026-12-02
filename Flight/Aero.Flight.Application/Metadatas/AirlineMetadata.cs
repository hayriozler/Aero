using Aero.Flight.Contracts.Requests.Metadatas;
using Aero.Flight.Contracts.Responses.Metadatas;
using Aero.Flight.Domain.Metadatas;
using System.Linq.Expressions;

namespace Aero.Flight.Application.Metadatas;



public sealed class AirlineMetadataMap : IMetadataMap<Airline, AirlineRequest, AirlineResponse>
{
    public string GetCode(Airline entity) => entity.Id;

    public Airline Create(AirlineRequest r) => Airline.Create(r.Code, r.IataCode, r.Name, r.DisplayName);

    public void Apply(Airline e, AirlineRequest r) => e.Update(
        r.IcaoCode, r.Callsign, r.Name, r.DisplayName,
        r.ParentAirlineCode, r.CountryCode);

    public AirlineResponse ToResponse(Airline e) => new(
        e.Id, e.IataCode, e.IcaoCode, e.FlightNumberCode, e.Callsign, e.Name, e.DisplayName,
        e.ParentAirlineCode, e.CountryCode);

    public Expression<Func<Airline, string>> CodeSelector { get; } = e => e.Id;

    // Same shape as ToResponse, but as an expression so MetadataListQueryHandler can hand it to EF
    // and get a SELECT with only these columns instead of loading the full Airline row.
    public Expression<Func<Airline, AirlineResponse>> Projection { get; } = e => new AirlineResponse(
        e.Id, e.IataCode, e.IcaoCode, e.FlightNumberCode, e.Callsign, e.Name, e.DisplayName,
        e.ParentAirlineCode, e.CountryCode);
}
