using Microsoft.Extensions.Configuration;

internal static class TenantConnectionString
{
    public const string Name = "tenant";

    // Later sources win, so the value injected by Aspire (ConnectionStrings__tenant) overrides user secrets.
    public static string Resolve(string[] args)
        => new ConfigurationBuilder()
            .AddUserSecrets(typeof(TenantConnectionString).Assembly, optional: true)
            .AddEnvironmentVariables()
            .AddCommandLine(args)
            .Build()
            .GetConnectionString(Name)!;
}
