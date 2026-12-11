using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Domain.Aggregates.Bags;
using Aero.Scanner.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aero.Scanner.Application.TextMessages.Handlers;

/// <summary>What the handlers share: the BRS database, the logger and the small lookups (class map, bag history, text trimming).</summary>
public sealed class BrsOperations(IScannerDbContext db, ILogger logger)
{
    public IScannerDbContext Db { get; } = db;
    public ILogger Logger { get; } = logger;

    public const int TagLength = 10;

    // The class of the passenger after the airline's class map; F is first, C and J are business, anything else economy.
    public async Task<BaggageClass> ClassOfAsync(string airline, char? sourceClass, CancellationToken ct)
    {
        if (sourceClass is not { } source)
            return BaggageClass.Economy;
        var mapped = await Db.AirlineClassMapSet
            .Where(m => m.AirlineCode == airline && m.SourceClass == source)
            .Select(m => (char?)m.TargetClass)
            .FirstOrDefaultAsync(ct) ?? source;
        return char.ToUpperInvariant(mapped) switch
        {
            'F' => BaggageClass.First,
            'C' or 'J' => BaggageClass.Business,
            _ => BaggageClass.Economy
        };
    }

    public async Task AddDepartureHistoryAsync(DepartureBag bag, long textMessageId, string eventId, CancellationToken ct)
    {
        // A bag that is not saved yet has no history; for a saved bag the same message is written once.
        if (bag.Id != 0 && await Db.DepartureBagEventSet.AnyAsync(h => h.BagId == bag.Id && h.MessageId == textMessageId && h.EventId == eventId, ct))
            return;
        Db.DepartureBagEventSet.Add(DepartureBagEvent.Create(bag, textMessageId, eventId));
    }

    public async Task AddArrivalHistoryAsync(ArrivalBag bag, long textMessageId, string eventId, CancellationToken ct)
    {
        if (bag.Id != 0 && await Db.ArrivalBagEventSet.AnyAsync(h => h.BagId == bag.Id && h.MessageId == textMessageId && h.EventId == eventId, ct))
            return;
        Db.ArrivalBagEventSet.Add(ArrivalBagEvent.Create(bag, textMessageId, eventId));
    }

    public static string? Trim(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim() is { } t && t.Length > max ? t[..max] : value.Trim();
}
