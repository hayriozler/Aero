using Aero.Flight.Contracts.Requests.Metadatas;
using Aero.Flight.Contracts.Responses.Metadatas;
using Aero.Flight.Domain.Metadatas;
using System.Linq.Expressions;

namespace Aero.Flight.Application.Metadatas;



public sealed class CheckinClassMetadataMap : IMetadataMap<CheckinClass, CheckinClassRequest, CheckinClassResponse>
{
    public string GetCode(CheckinClass entity) => entity.Id;

    public CheckinClass Create(CheckinClassRequest r) => CheckinClass.Create(r.Code, r.Description);

    public void Apply(CheckinClass e, CheckinClassRequest r) => e.Update(r.Description);

    public CheckinClassResponse ToResponse(CheckinClass e) => new(e.Id, e.Description);

    public Expression<Func<CheckinClass, string>> CodeSelector { get; } = e => e.Id;

    public Expression<Func<CheckinClass, CheckinClassResponse>> Projection { get; } =
        e => new CheckinClassResponse(e.Id, e.Description);
}
