using Aero.Shared.Domain.Tenancy;
using Aero.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aero.Tenant.Migrations.Seeder;

// Fills the catalog's Timezone table from Seeds/timezones.csv (code = IANA id, description), adding new zones and
// updating changed descriptions. Zones no longer in the file are kept: a tenant or an airport may still use them.
internal sealed partial class TimezoneSeeder(TenantDbContext db, ILogger<TimezoneSeeder> logger)
{
    private const string _resourceName = "Aero.Tenant.Migrations.Seeds.timezones.csv";

    public async Task SeedAsync(CancellationToken ct)
    {
        var rows = ReadRows();
        var existing = await db.TimezoneSet.ToDictionaryAsync(t => t.Code, StringComparer.OrdinalIgnoreCase, ct);
        var added = 0;
        foreach (var (code, description) in rows)
        {
            if (existing.TryGetValue(code, out var zone))
            {
                zone.Update(description);
                continue;
            }

            db.TimezoneSet.Add(Timezone.Create(code, description));
            added++;
        }

        await db.SaveChangesAsync(ct);
        LogSeeded(logger, rows.Count, added);
    }

    private static List<(string Code, string Description)> ReadRows()
    {
        using var stream = typeof(TimezoneSeeder).Assembly.GetManifestResourceStream(_resourceName)
            ?? throw new InvalidOperationException($"The embedded resource '{_resourceName}' is missing.");
        using var reader = new StreamReader(stream);

        var rows = new List<(string, string)>();
        reader.ReadLine(); // code,description
        while (reader.ReadLine() is { } line)
        {
            // Neither column holds a comma or quotes, so the first comma splits them.
            var comma = line.IndexOf(',');
            if (comma <= 0)
                continue;
            var code = line[..comma].Trim();
            var description = line[(comma + 1)..].Trim();
            rows.Add((code, description.Length == 0 ? code : description));
        }

        return rows;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Time zones: {Count} in the list, {Added} added.")]
    private static partial void LogSeeded(ILogger logger, int count, int added);
}
