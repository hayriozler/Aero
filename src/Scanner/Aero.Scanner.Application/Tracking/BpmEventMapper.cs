using System.Globalization;
using Aero.Scanner.Application.Flights;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Application.Tracking;

/// <summary>What a BPM says happened to a bag, and when.</summary>
public static class BpmEventMapper
{
    /// <summary>The .B codes. OND and ONA are kept as seen: their meaning is not confirmed.</summary>
    private static readonly string[] _statusCodes = ["NAL", "OFF", "UNS", "OND", "ONA"];

    public static bool IsStatusCode(string? code) => code is not null && _statusCodes.Contains(code, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The first that applies: the .B status code, the tracking point the read location stands for, the .U load unit (with a
    /// compartment: in the aircraft), else seen. <c>containerLoads</c> says that the site counts a container scan as loaded
    /// (<see cref="ScannerSettingKeys.ContainerLoads"/>). An arriving bag is never loaded: its load unit, with or without a
    /// compartment, only says that it is containerised.
    /// </summary>
    public static TrackingEventType EventTypeOf(string? statusCode, TrackingPoint? point, TrackingDirection direction,
        bool hasLoadUnit, bool hasCompartment, bool containerLoads)
    {
        if (!string.IsNullOrWhiteSpace(statusCode))
        {
            return statusCode.ToUpperInvariant() switch
            {
                "NAL" => TrackingEventType.NotLoaded,
                "OFF" => TrackingEventType.Offloaded,
                "UNS" => TrackingEventType.NotSeen,
                _ => TrackingEventType.Seen
            };
        }

        var departure = direction != TrackingDirection.Arrival;
        var type = point is not null ? At(point, direction)
            : hasCompartment && departure ? TrackingEventType.LoadedOnAircraft
            : hasLoadUnit || hasCompartment ? TrackingEventType.Containerised
            : TrackingEventType.Seen;
        return type == TrackingEventType.Containerised && containerLoads && departure ? TrackingEventType.LoadedOnAircraft : type;
    }

    private static TrackingEventType At(TrackingPoint point, TrackingDirection direction)
    {
        var departure = direction != TrackingDirection.Arrival;
        if (point.CountsAsAircraftLoad && departure)
            return TrackingEventType.LoadedOnAircraft;
        return point.PointType switch
        {
            TrackingPointType.CheckIn or TrackingPointType.BagDrop => TrackingEventType.Accepted,
            TrackingPointType.Screening => TrackingEventType.Screened,
            TrackingPointType.Sorter or TrackingPointType.MakeUp => TrackingEventType.Sorted,
            TrackingPointType.ContainerBuild => TrackingEventType.Containerised,
            TrackingPointType.Aircraft => departure ? TrackingEventType.LoadedOnAircraft : TrackingEventType.UnloadedFromAircraft,
            TrackingPointType.ArrivalUnload => TrackingEventType.UnloadedFromAircraft,
            // An inbound bag is handed over at the exchange; an outbound one is taken over there.
            TrackingPointType.TransferExchange => departure ? TrackingEventType.TransferAcquired : TrackingEventType.TransferDelivered,
            TrackingPointType.ClaimBelt or TrackingPointType.SpecialClaim => TrackingEventType.DeliveredToArrivals,
            _ => TrackingEventType.Seen
        };
    }

    /// <summary>
    /// The .J date (ddMMM) and time (HHmm or HHmmss, then L for the time at the station or Z for UTC) as UTC. The year is the one
    /// that puts the date nearest to the receipt. Null when either is missing or unreadable.
    /// </summary>
    public static DateTime? ProcessedUtc(string? date, string? time, DateTime receivedUtc, ITenantTimeZone zone)
    {
        if (date is not { Length: 5 } || time is not { Length: 5 or 7 })
            return null;
        var suffix = char.ToUpperInvariant(time[^1]);
        if (suffix is not ('L' or 'Z')
            || !TimeOnly.TryParseExact(time[..^1], time.Length == 5 ? "HHmm" : "HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var clock))
            return null;

        var received = DateOnly.FromDateTime(receivedUtc);
        DateOnly? day = null;
        for (var year = received.Year + 1; year >= received.Year - 1; year--)
        {
            if (DateOnly.TryParseExact(string.Create(CultureInfo.InvariantCulture, $"{date}{year}"), "ddMMMyyyy",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var candidate)
                && (day is not { } best || Math.Abs(candidate.DayNumber - received.DayNumber) < Math.Abs(best.DayNumber - received.DayNumber)))
                day = candidate;
        }
        if (day is not { } found)
            return null;

        var moment = found.ToDateTime(clock);
        return suffix == 'Z' ? DateTime.SpecifyKind(moment, DateTimeKind.Utc) : zone.ToUtc(moment);
    }

    /// <summary>The setting of the site, see <see cref="ScannerSettingKeys.ContainerLoads"/>.</summary>
    public static async Task<bool> ContainerLoadsAsync(IScannerDbContext db, CancellationToken ct)
    {
        var value = await db.SystemConfigurationSet.AsNoTracking()
            .Where(s => s.Key == ScannerSettingKeys.ContainerLoads)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct);
        return value?.Trim() is { } set && (set == "1" || set.Equals("true", StringComparison.OrdinalIgnoreCase));
    }
}
