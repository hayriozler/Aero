using Aero.Fids.Domain.Boards;
using Aero.Fids.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aero.Fids.Migrations.Seeders;

// The screens of Terminal B. Adds missing ones and corrects changed ones by name; never deletes.
// Gate and counter codes match the Flight seed data (gates.csv, counters.csv).
internal sealed class DisplayClientSeeder(FidsDbContext db, ILogger<DisplayClientSeeder> logger)
{
    private const string _terminal = "Terminal B";

    private sealed record Screen(string Name, string Type, string? ResourceCode, int ScreenCount = 1);

    private static readonly Screen[] _screens =
    [
        new("B_Dep_Hall", DisplayClientTypes.DepartureFlightList, null),
        new("B_Dep_Bank", DisplayClientTypes.DepartureFlightList, null, ScreenCount: 3),

        new("B_Arr_Hall", DisplayClientTypes.ArrivalFlightList, null),
        new("B_Arr_Bank", DisplayClientTypes.ArrivalFlightList, null, ScreenCount: 3),

        .. new[] { "B01", "B02", "B03", "B04", "B05" }
            .Select(code => new Screen($"B_Gate_{code}", DisplayClientTypes.Gate, code)),
        .. Enumerable.Range(1, 4)
            .Select(code => new Screen($"B_Arr_Belt_B{code}", DisplayClientTypes.ArrivalBelt, $"B{code}")),
        .. Enumerable.Range(1, 4)
            .Select(code => new Screen($"B_Dep_Belt_B{code}", DisplayClientTypes.DepartureBelt, $"B{code}")),
        .. Enumerable.Range(17, 10)
            .Select(code => new Screen($"B_Counter_{code}", DisplayClientTypes.Counter, code.ToString())),
    ];

    public async Task SeedAsync(CancellationToken ct)
    {
        var existing = await db.DisplayClientSet.ToDictionaryAsync(d => d.Name, StringComparer.Ordinal, ct);
        var now = DateTimeOffset.UtcNow;
        var added = 0;
        var updated = 0;

        foreach (var s in _screens)
        {
            if (existing.TryGetValue(s.Name, out var current))
            {
                if (current.Type == s.Type && current.ResourceCode == s.ResourceCode && current.Location == _terminal &&
                    current.ScreenCount == s.ScreenCount)
                    continue;

                current.Update(s.Name, s.Type, s.ResourceCode, _terminal, s.ScreenCount, current.IsActive, now);
                updated++;
            }
            else
            {
                db.DisplayClientSet.Add(DisplayClient.Create(s.Name, s.Type, s.ResourceCode, _terminal, s.ScreenCount, now));
                added++;
            }
        }

        if (added == 0 && updated == 0)
            return;

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded {Added} new and updated {Updated} display clients.", added, updated);
    }
}
