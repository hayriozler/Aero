using Aero.Fids.Domain.Boards;
using Aero.Fids.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aero.Fids.Migrations.Seeders;

// The screens of Terminal 1. Adds missing ones and corrects changed ones by name; never deletes.
// Gate and counter codes match the Flight seed data (gates.csv, counters.csv).
internal sealed class DisplayClientSeeder(FidsDbContext db, ILogger<DisplayClientSeeder> logger)
{
    private const string _terminal = "Terminal 1";

    private sealed record Screen(string Name, string Type, string? ResourceCode, int ScreenCount = 1);

    private static readonly Screen[] _screens =
    [
        new("T1_Dep_Hall", DisplayClientTypes.DepartureFlightList, null),
        new("T1_Dep_Bank", DisplayClientTypes.DepartureFlightList, null, ScreenCount: 3),

        new("T1_Arr_Hall", DisplayClientTypes.ArrivalFlightList, null),
        new("T1_Arr_Bank", DisplayClientTypes.ArrivalFlightList, null, ScreenCount: 3),

        .. new[] { "08", "09", "10", "11", "12" }
            .Select(code => new Screen($"T1_Gate_{code}", DisplayClientTypes.Gate, code)),
        .. Enumerable.Range(101, 4)
            .Select(code => new Screen($"T1_Arr_Belt_{code}", DisplayClientTypes.ArrivalBelt, code.ToString())),
        .. Enumerable.Range(101, 4)
            .Select(code => new Screen($"T1_Dep_Belt_{code}", DisplayClientTypes.DepartureBelt, code.ToString())),
        .. Enumerable.Range(101, 10)
            .Select(code => new Screen($"T1_Counter_{code}", DisplayClientTypes.Counter, code.ToString())),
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
