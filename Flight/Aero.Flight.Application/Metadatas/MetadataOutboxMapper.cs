using Aero.Flight.Application.Interfaces;
namespace Aero.Flight.Application.Metadatas;

public sealed class MetadataOutboxMapper<TEntity, TRequest, TResponse>(
    IMetadataMap<TEntity, TRequest, TResponse> map) : IMetadataOutboxMapper
    where TEntity : class
{
    public Type EntityType => typeof(TEntity);
    public string EntityName => typeof(TEntity).Name;
    public string GetCode(object entity) => map.GetCode((TEntity)entity);
    public object ToResponse(object entity) => map.ToResponse((TEntity)entity)!;
}
