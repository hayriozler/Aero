using Aero.Flight.Application.Metadatas.Queries;
using Aero.Flight.Contracts.Datasets;
using Aero.Flight.Contracts.Responses.Metadatas;
using Aero.Flight.Domain.Metadatas;
using Aero.Shared.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Aero.Flight.Application.Datasets;

// The same lists, from the same handlers, as the GET /api/metadata/{name} endpoints.
internal sealed class MetadataDatasetProvider(IServiceProvider services)
{
    private static readonly Dictionary<string, Func<IServiceProvider, CancellationToken, Task<IReadOnlyCollection<object>>>> _sources =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [MetadataDatasetNames.Airports] = Source<Airport, AirportResponse>(),
            [MetadataDatasetNames.Airlines] = Source<Airline, AirlineResponse>(),
            [MetadataDatasetNames.Countries] = Source<Country, CountryResponse>(),
            [MetadataDatasetNames.Terminals] = Source<Terminal, TerminalResponse>(),
            [MetadataDatasetNames.Gates] = Source<Gate, GateResponse>(),
            [MetadataDatasetNames.Counters] = Source<Counter, CounterResponse>(),
            [MetadataDatasetNames.ArrivalBelts] = Source<ArrivalBelt, ArrivalBeltResponse>(),
            [MetadataDatasetNames.DepartureBelts] = Source<DepartureBelt, DepartureBeltResponse>(),
            [MetadataDatasetNames.ParkPositions] = Source<ParkPosition, ParkPositionResponse>(),
        };

    public async Task<Dictionary<string, IReadOnlyCollection<object>>> LoadAsync(DatasetFilters filters, CancellationToken ct)
    {
        IEnumerable<string> names = filters.Names is { Count: > 0 } ? filters.Names : MetadataDatasetNames.All;
        var result = new Dictionary<string, IReadOnlyCollection<object>>(StringComparer.Ordinal);
        foreach (var name in names.Select(n => n.ToLowerInvariant()))
            result[name] = await _sources[name](services, ct);
        return result;
    }

    private static Func<IServiceProvider, CancellationToken, Task<IReadOnlyCollection<object>>> Source<TEntity, TResponse>()
        where TEntity : class
        where TResponse : notnull =>
        async (sp, ct) =>
        {
            var handler = sp.GetRequiredService<IQueryHandler<MetadataListQuery<TEntity>, IReadOnlyList<TResponse>>>();
            var rows = await handler.HandleAsync(new MetadataListQuery<TEntity>(), ct);
            return [.. rows.Cast<object>()];
        };
}
