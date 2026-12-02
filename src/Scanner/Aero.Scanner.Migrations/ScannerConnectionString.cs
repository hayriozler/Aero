using Microsoft.Extensions.Configuration;

namespace Aero.Scanner.Migrations;

internal static class ScannerConnectionString
{
    public const string Name = "aeroscan";

    public static string? Resolve(string[] args)
        => new ConfigurationBuilder()
            .AddUserSecrets(typeof(ScannerConnectionString).Assembly, optional: true)
            .AddEnvironmentVariables()
            .AddCommandLine(args)
            .Build()
            .GetConnectionString(Name);
}
