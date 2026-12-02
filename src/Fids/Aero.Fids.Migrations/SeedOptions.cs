namespace Aero.Fids.Migrations;

public sealed class SeedOptions
{
    public const string Section = "Seed";

    public string AdminUsername { get; init; } = "admin";
    public string AdminRealName { get; init; } = "System Administrator";

    // Secret: the AppHost passes it as Seed__AdminPassword.
    public string AdminPassword { get; init; } = string.Empty;
}
