using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Aero.Shared.Infrastructure.Tenancy;

/// <summary>
/// Lets a deployment use different PostgreSQL roles for running the migrations and for running each service.
/// Nothing changes while the settings below are empty: every connection string keeps the user it was built with.
/// <list type="bullet">
/// <item><c>Migrator:Username</c> / <c>Migrator:Password</c> (migration projects): the privileged role the migrations
/// connect with to the tenant databases, whatever user the catalog stores for the service.</item>
/// <item><c>Tenancy:DatabaseUsers:{Flight|Fids|Scanner|TextParser}:Username</c> / <c>:Password</c>
/// (<c>Aero.Tenant.Migrations</c>): the restricted role a service connects with at run time. It is written into the
/// connection string that the tenant catalog stores for that interface.</item>
/// </list>
/// </summary>
public static class DatabaseCredentials
{
    public const string MigratorSection = "Migrator";
    public const string RuntimeUsersSection = "Tenancy:DatabaseUsers";

    /// <summary>The connection string a migration project uses: the stored one with the migrator role, when one is configured.</summary>
    public static string ForMigrations(string connectionString, IConfiguration configuration)
        => With(connectionString, configuration.GetSection(MigratorSection));

    /// <summary>The connection string stored in the catalog for an interface: the one given with that interface's run time role, when one is configured.</summary>
    public static string ForInterface(string connectionString, IConfiguration configuration, string interfaceName)
        => With(connectionString, configuration.GetSection($"{RuntimeUsersSection}:{interfaceName}"));

    private static string With(string connectionString, IConfigurationSection section)
    {
        var username = section["Username"];
        if (string.IsNullOrWhiteSpace(username))
            return connectionString;

        var builder = new NpgsqlConnectionStringBuilder(connectionString) { Username = username };
        var password = section["Password"];
        if (!string.IsNullOrEmpty(password))
            builder.Password = password;
        return builder.ConnectionString;
    }
}
