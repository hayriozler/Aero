namespace Aero.Flight.Web.Services.Flights;

// The server refuses every change to a billed flight; the screens use this to show it as read-only.
public static class BilledFlight
{
    public const string ConfirmTitle = "Set to Billed";
    public const string ConfirmYes = "Set to Billed";

    public static bool Is(string? status) => string.Equals(status, "BIL", StringComparison.OrdinalIgnoreCase);

    // Billing cannot be undone, so every screen that sets a flight status asks here first.
    public static async Task<bool> MaySetStatusAsync(string? current, string? next, string? flight, Func<string, string, Task<bool?>> ask) =>
        !Is(next) || Is(current) || await ask(ConfirmTitle,
            $"{flight ?? "This flight"} will become permanently read-only and cannot be changed back. Set it to Billed (BIL)?") == true;
}
