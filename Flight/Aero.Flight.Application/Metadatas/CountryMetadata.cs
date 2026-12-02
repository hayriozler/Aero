using Aero.Flight.Contracts.Requests.Metadatas;
using Aero.Flight.Contracts.Responses.Metadatas;
using Aero.Flight.Domain.Metadatas;
using System.Linq.Expressions;

namespace Aero.Flight.Application.Metadatas;



public sealed class CountryMetadataMap : IMetadataMap<Country, CountryRequest, CountryResponse>
{
    public string GetCode(Country entity) => entity.Id;

    public Country Create(CountryRequest r) => Country.Create(r.Code, r.Name, r.CountryTypeCode);

    public void Apply(Country e, CountryRequest r) => e.Update(r.Name, r.CountryTypeCode);

    public CountryResponse ToResponse(Country e) => new(
        e.Id, e.Name, e.CountryTypeCode);

    public Expression<Func<Country, string>> CodeSelector { get; } = e => e.Id;

    public Expression<Func<Country, CountryResponse>> Projection { get; } = e => new CountryResponse(
        e.Id, e.Name, e.CountryTypeCode);
}
