namespace Aero.Fids.Domain.Flights;

public static class InternalFlightStatuses
{
    public const string Scheduled = "SCHEDULED";
    public const string Boarding = "BOARDING";
    public const string Departed = "DEPARTED";
    public const string Landed = "LANDED";
    // The whole process of the flight is over (an invoicing status such as INV): nothing is left to show or handle.
    public const string Completed = "COMPLETED";
    public const string Cancelled = "CANCELLED";
    public const string Diverted = "DIVERTED";
    public const string Unknown = "UNKNOWN";

    public static readonly IReadOnlyList<string> All = [Scheduled, Boarding, Departed, Landed, Completed, Cancelled, Diverted, Unknown];
}

public static class InternalResourceStatuses
{
    public const string Open = "OPEN";
    public const string Closed = "CLOSED";
    public const string Unknown = "UNKNOWN";

    // A status code mapped to Ignore is skipped: the resource it belongs to is left out of the screens, and nothing else happens.
    public const string Ignore = "IGNORE";

    public static readonly IReadOnlyList<string> All = [Open, Closed, Unknown, Ignore];
}
