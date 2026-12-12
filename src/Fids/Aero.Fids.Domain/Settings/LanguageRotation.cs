namespace Aero.Fids.Domain.Settings;

/// <summary>Whether the screens change language by themselves, through which languages and how long each one stays.</summary>
public sealed record LanguageRotation(bool Enabled, IReadOnlyList<string> Languages, int Seconds)
{
    public const int MinSeconds = 10;
    public const int MaxSeconds = 3600;
    public const int DefaultSeconds = 30;

    public static readonly LanguageRotation Off = new(false, [], DefaultSeconds);
}
