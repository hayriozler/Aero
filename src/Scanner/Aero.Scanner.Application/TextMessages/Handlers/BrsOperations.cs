using Aero.Scanner.Application.Flights;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Application.Tracking;
using Aero.Scanner.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aero.Scanner.Application.TextMessages.Handlers;

/// <summary>What the handlers share: the BRS database, the tracking recorder, the logger and the small lookups (class map, text trimming).</summary>
public sealed class BrsOperations(IScannerDbContext db, TrackingRecorder tracking, ITenantTimeZone timeZone, ILogger logger)
{
    public IScannerDbContext Db { get; } = db;
    public TrackingRecorder Tracking { get; } = tracking;
    public ILogger Logger { get; } = logger;
    public ITenantTimeZone TimeZone { get; } = timeZone;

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

    public static string? Trim(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim() is { } t && t.Length > max ? t[..max] : value.Trim();
}
