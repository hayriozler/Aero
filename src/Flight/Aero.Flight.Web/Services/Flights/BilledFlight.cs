namespace Aero.Flight.Web.Services.Flights;

// The server refuses every change to a billed flight; the screens use this to show it as read-only.
public static class BilledFlight
{
    public static bool Is(string? status) => string.Equals(status, "BIL", StringComparison.OrdinalIgnoreCase);
}
