using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Aero.Shared.Infrastructure.Tenancy;

public static class TenantConnectionString
{
    public const string Name = "tenant";
    public static string Resolve(string[] args)
        => new ConfigurationBuilder()
            .AddUserSecrets(typeof(TenantConnectionString).Assembly, optional: true)
            .AddEnvironmentVariables()
            .AddCommandLine(args)
            .Build()
            .GetConnectionString(Name)!;
}
