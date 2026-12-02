using Aero.Flight.Contracts.Requests.Metadatas;
using Aero.Flight.Contracts.Responses.Metadatas;
using Aero.Flight.Domain.Metadatas;
using System.Linq.Expressions;

namespace Aero.Flight.Application.Metadatas;



public sealed class CompanyTypeMetadataMap : IMetadataMap<CompanyType, CompanyTypeRequest, CompanyTypeResponse>
{
    public string GetCode(CompanyType entity) => entity.Id;

    public CompanyType Create(CompanyTypeRequest r) => CompanyType.Create(r.Code, r.Description);

    public void Apply(CompanyType e, CompanyTypeRequest r) => e.Update(r.Description);

    public CompanyTypeResponse ToResponse(CompanyType e) => new(e.Id, e.Description);

    public Expression<Func<CompanyType, string>> CodeSelector { get; } = e => e.Id;

    public Expression<Func<CompanyType, CompanyTypeResponse>> Projection { get; } =
        e => new CompanyTypeResponse(e.Id, e.Description);
}
