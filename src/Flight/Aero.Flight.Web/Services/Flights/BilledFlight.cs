namespace Aero.Flight.Web.Services.Flights;

// The server refuses every change to an invoiced flight; the screens use this to show it as read-only.
public static class BilledFlight
{
    // Web does not reference Domain; a test checks that this equals FlightStatusCodes.Invoiced.
    public const string InvoicedCode = "INV";

    public const string ConfirmTitle = "Set to Invoiced";
    public const string ConfirmYes = "Set to Invoiced";

    public static bool Is(string? status) => string.Equals(status, InvoicedCode, StringComparison.OrdinalIgnoreCase);

    // Invoicing cannot be undone, so every screen that sets a flight status asks here first.
    public static async Task<bool> MaySetStatusAsync(string? current, string? next, string? flight, Func<string, string, Task<bool?>> ask) =>
        !Is(next) || Is(current) || await ask(ConfirmTitle,
            $"{flight ?? "This flight"} will become permanently read-only and cannot be changed back. Set it to Invoiced ({InvoicedCode})?") == true;
}
