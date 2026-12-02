using Aero.Fids.Domain.Flights;
using Aero.Shared.Domain;

namespace Aero.Fids.Tests;

internal sealed class FakeClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

internal static class Flights
{
    public static FidsFlight Make(
        long id, string flightType = FlightTypes.Arrival, string status = InternalFlightStatuses.Scheduled,
        DateOnly? flightDate = null, DateTimeOffset? scheduled = null, DateTimeOffset? estimated = null,
        IReadOnlyList<FidsResource>? resources = null)
    {
        var sched = scheduled ?? new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        return new FidsFlight(
            id, flightType, [new FidsFlightDesignator("TK", id.ToString())],
            flightDate ?? DateOnly.FromDateTime(sched.UtcDateTime), status, sched, "00:00", estimated, null, null, "IST", resources ?? []);
    }
}
