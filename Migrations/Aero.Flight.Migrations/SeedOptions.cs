namespace Aero.Flight.Migrations;

public sealed class SeedOptions
{
    public const string Section = "Seed";

    public string AdminUsername { get; init; } = "admin";
    public string AdminRealName { get; init; } = "System Administrator";
    public string NormalUsername { get; init; } = "operator";
    public string NormalRealName { get; init; } = "Terminal Operator";
    public string ReadOnlyUsername { get; init; } = "viewer";
    public string ReadOnlyRealName { get; init; } = "Read-Only Viewer";

    // Secrets: the AppHost passes these as Seed__<Name>.
    public string AdminPassword { get; init; } = string.Empty;
    public string NormalPassword { get; init; } = string.Empty;
    public string ReadOnlyPassword { get; init; } = string.Empty;
}
