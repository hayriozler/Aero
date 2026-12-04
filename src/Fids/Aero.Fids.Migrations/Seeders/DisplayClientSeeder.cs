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
    private const string _departureBank = "T1_Dep_Bank";
    private const string _arrivalBank = "T1_Arr_Bank";

    private sealed record Screen(string Name, string Type, string? ResourceCode, string? BankName, int? BankPosition);

    private static readonly Screen[] _screens =
    [
        new("T1_Dep_Hall", DisplayClientTypes.DepartureFlightList, null, null, null),
        new("T1_Dep_Bank_1", DisplayClientTypes.DepartureFlightList, null, _departureBank, 1),
        new("T1_Dep_Bank_2", DisplayClientTypes.DepartureFlightList, null, _departureBank, 2),
        new("T1_Dep_Bank_3", DisplayClientTypes.DepartureFlightList, null, _departureBank, 3),

        new("T1_Arr_Hall", DisplayClientTypes.ArrivalFlightList, null, null, null),
        new("T1_Arr_Bank_1", DisplayClientTypes.ArrivalFlightList, null, _arrivalBank, 1),
        new("T1_Arr_Bank_2", DisplayClientTypes.ArrivalFlightList, null, _arrivalBank, 2),
        new("T1_Arr_Bank_3", DisplayClientTypes.ArrivalFlightList, null, _arrivalBank, 3),

        .. new[] { "08", "09", "10", "11", "12" }
            .Select(code => new Screen($"T1_Gate_{code}", DisplayClientTypes.Gate, code, null, null)),
        .. Enumerable.Range(101, 10)
            .Select(code => new Screen($"T1_Counter_{code}", DisplayClientTypes.Counter, code.ToString(), null, null)),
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
                    current.BankName == s.BankName && current.BankPosition == s.BankPosition)
                    continue;

                current.Update(s.Name, s.Type, s.ResourceCode, _terminal, s.BankName, s.BankPosition, current.IsActive, now);
                updated++;
            }
            else
            {
                db.DisplayClientSet.Add(DisplayClient.Create(s.Name, s.Type, s.ResourceCode, _terminal, s.BankName, s.BankPosition, now));
                added++;
            }
        }

        if (added == 0 && updated == 0)
            return;

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded {Added} new and updated {Updated} display clients.", added, updated);
    }
}
