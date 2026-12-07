namespace Aero.Scanner.Contracts.Consts;

public static class ResourceNames
{
    public const string CheckIn = "CheckIn";
    public const string Gate = "Gate";
    public const string Carousel = "Carousel";
}

// What a ResourceStatusMap translates a source status to; the same four values Aero.Fids uses.
public static class ResourceStatusCodes
{
    public const string Open = "OPEN";
    public const string Closed = "CLOSED";
    public const string Unknown = "UNKNOWN";

    // A source status mapped to Ignore is skipped: the resource is treated as if it had reported nothing.
    public const string Ignore = "IGNORE";

    public static readonly IReadOnlyList<string> All = [Open, Closed, Unknown, Ignore];

    public static bool IsValid(string? value) =>
        value is not null && All.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase);
}
