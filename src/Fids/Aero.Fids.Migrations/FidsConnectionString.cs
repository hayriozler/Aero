using Microsoft.Extensions.Configuration;

namespace Aero.Fids.Migrations;

internal class FidsConnectionString
{
    public const string Name = "fids";

    public static string? Resolve(string[] args)
        => new ConfigurationBuilder()
            .AddUserSecrets(typeof(FidsConnectionString).Assembly, optional: true)
            .AddEnvironmentVariables()
            .AddCommandLine(args)
            .Build()
            .GetConnectionString(Name)!;
}
