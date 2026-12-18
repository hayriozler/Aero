using Aero.Shared.Infrastructure.Tenancy;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Aero.Fids.Tests;

public class DatabaseCredentialsTests
{
    private const string _stored = "Host=postgres;Port=5432;Database=ZMA_AERO_FLIGHT;Username=sc_aero_flight;Password=runtime-pw";

    private static IConfiguration Configuration(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

    [Fact]
    public void Without_settings_the_connection_string_is_unchanged()
    {
        Assert.Equal(_stored, DatabaseCredentials.ForMigrations(_stored, Configuration()));
        Assert.Equal(_stored, DatabaseCredentials.ForInterface(_stored, Configuration(), "Flight"));
    }

    [Fact]
    public void Migrations_use_the_migrator_role_and_keep_host_and_database()
    {
        var configuration = Configuration(("Migrator:Username", "sc_aero_migrator"), ("Migrator:Password", "migrator-pw"));

        var builder = new NpgsqlConnectionStringBuilder(DatabaseCredentials.ForMigrations(_stored, configuration));

        Assert.Equal("sc_aero_migrator", builder.Username);
        Assert.Equal("migrator-pw", builder.Password);
        Assert.Equal("postgres", builder.Host);
        Assert.Equal("ZMA_AERO_FLIGHT", builder.Database);
    }

    [Fact]
    public void A_stored_interface_string_gets_the_role_of_its_own_interface_only()
    {
        var configuration = Configuration(
            ("Tenancy:DatabaseUsers:Fids:Username", "sc_fids_user"), ("Tenancy:DatabaseUsers:Fids:Password", "fids-pw"));

        var fids = new NpgsqlConnectionStringBuilder(DatabaseCredentials.ForInterface(_stored, configuration, "Fids"));
        Assert.Equal("sc_fids_user", fids.Username);
        Assert.Equal("fids-pw", fids.Password);

        Assert.Equal(_stored, DatabaseCredentials.ForInterface(_stored, configuration, "Flight"));
    }

    [Fact]
    public void A_username_without_a_password_keeps_the_password_of_the_string()
    {
        var configuration = Configuration(("Migrator:Username", "sc_aero_migrator"));

        var builder = new NpgsqlConnectionStringBuilder(DatabaseCredentials.ForMigrations(_stored, configuration));

        Assert.Equal("sc_aero_migrator", builder.Username);
        Assert.Equal("runtime-pw", builder.Password);
    }
}
