using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.Metadatas.Commands;
using Aero.Shared.Application;

namespace Aero.Flight.Application.Metadatas.Handlers;

public sealed class MetadataCreateCommandHandler<TEntity, TRequest, TResponse>(
    IFlightDbContext db, IMetadataMap<TEntity, TRequest, TResponse> map)
    : ICommandHandler<MetadataCreateCommand<TEntity, TRequest>, TResponse>
    where TEntity : class
{
    public async Task<TResponse> HandleAsync(MetadataCreateCommand<TEntity, TRequest> command, CancellationToken ct)
    {
        var entity = map.Create(command.Request);
        map.Apply(entity, command.Request);
        db.Add(entity);
        await db.SaveChangesAsync(ct);
        return map.ToResponse(entity);
    }
}
