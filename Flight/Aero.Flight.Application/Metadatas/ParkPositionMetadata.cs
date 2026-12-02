using Aero.Flight.Contracts.Requests.Metadatas;
using Aero.Flight.Contracts.Responses.Metadatas;
using Aero.Flight.Domain.Metadatas;
using System.Linq.Expressions;

namespace Aero.Flight.Application.Metadatas;


public sealed class ParkPositionMetadataMap : IMetadataMap<ParkPosition, ParkPositionRequest, ParkPositionResponse>
{
    public string GetCode(ParkPosition entity) => entity.Id;

    public ParkPosition Create(ParkPositionRequest r) => ParkPosition.Create(r.Code);

    public void Apply(ParkPosition e, ParkPositionRequest r) => e.Update(
        r.TypeCode, r.Description, r.Capacity,
        r.Latitude, r.Longitude, r.Angle);

    public ParkPositionResponse ToResponse(ParkPosition e) => new(
        e.Id, e.TypeCode, e.Description, e.Capacity,
        e.Latitude, e.Longitude, e.Angle);

    public Expression<Func<ParkPosition, string>> CodeSelector { get; } = e => e.Id;

    public Expression<Func<ParkPosition, ParkPositionResponse>> Projection { get; } = e => new ParkPositionResponse(
        e.Id, e.TypeCode, e.Description, e.Capacity,
        e.Latitude, e.Longitude, e.Angle);
}
