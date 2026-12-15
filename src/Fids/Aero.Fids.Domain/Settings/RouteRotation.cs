namespace Aero.Fids.Domain.Settings;

/// <summary>How long a screen shows each airport of a flight that has more than one before it shows the next.</summary>
public static class RouteRotation
{
    public const int MinSeconds = 2;
    public const int MaxSeconds = 60;
    public const int DefaultSeconds = 3;

    public static bool IsValid(int seconds) => seconds is >= MinSeconds and <= MaxSeconds;

    /// <summary>The saved seconds, or the default when nothing is saved or the saved value is out of range.</summary>
    public static int Parse(string? value) =>
        int.TryParse(value, out var seconds) && IsValid(seconds) ? seconds : DefaultSeconds;
}
