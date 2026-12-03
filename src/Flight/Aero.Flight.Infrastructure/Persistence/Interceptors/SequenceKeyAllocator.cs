using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace Aero.Flight.Infrastructure.Persistence.Interceptors;

public interface ISequenceKeyAllocator
{
    Task AssignAsync(DbContext context, IReadOnlyCollection<EntityEntry> added, CancellationToken ct);
}

public sealed class SequenceKeyAllocator : ISequenceKeyAllocator
{
    public async Task AssignAsync(DbContext context, IReadOnlyCollection<EntityEntry> added, CancellationToken ct)
    {
        var bySequence = added
            .Select(e => (Entry: e, Id: e.Properties.FirstOrDefault(p => p.Metadata.Name == "Id")))
            .Where(x => x.Id is { IsTemporary: true } && x.Id.Metadata.ClrType == typeof(long))
            .Select(x => (x.Entry, Id: x.Id!, Sequence: x.Id!.Metadata.GetSequenceName()))
            .Where(x => x.Sequence is not null)
            .GroupBy(x => (x.Id.Metadata.GetSequenceSchema(), x.Sequence));

        foreach (var group in bySequence)
        {
            var items = group.ToList();
            var name = group.Key.Item1 is { } schema ? $"\"{schema}\".\"{group.Key.Sequence}\"" : $"\"{group.Key.Sequence}\"";
            var values = await context.Database
                .SqlQueryRaw<long>("SELECT nextval({0}::regclass) AS \"Value\" FROM generate_series(1, {1})", name, items.Count)
                .ToListAsync(ct);

            for (var i = 0; i < items.Count; i++)
            {
                items[i].Id.CurrentValue = values[i];
                items[i].Id.IsTemporary = false;
            }
        }
    }
}
