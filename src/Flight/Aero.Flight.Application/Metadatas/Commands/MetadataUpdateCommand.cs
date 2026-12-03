namespace Aero.Flight.Application.Metadatas.Commands;

public sealed record MetadataUpdateCommand<TEntity, TRequest>(string Id, TRequest Request);
