namespace Aero.Tenant.Migrations.Seeder;

/// <summary>The tenants the tenant migration creates. Id is the tenant id, and the prefix of its database names.</summary>
public static class SeedTenants
{
    /// <summary>The tenant every environment has.</summary>
    public const string Primary = "ZMA";

    /// <summary>The second tenant that exists in Debug builds only (see <see cref="IsDebugBuild"/>).</summary>
    public const string DebugOnly = "AYT";

    /// <summary>True when this assembly was compiled with DEBUG. Release assemblies (the Docker images) are not.</summary>
    public static readonly bool IsDebugBuild =
#if DEBUG
        true;
#else
        false;
#endif

    // TimeZone: the IANA id of the airport's time zone, from the Timezone table.
    public static readonly (string Id, string Name, string TimeZone)[] All =
    [
        (Primary, "Zeta Metro Airport", "UTC"),
#if DEBUG
        // For local runs only (login tenant box, multi-tenant behaviour). Compiled out of Release, so the images built by
        // deploy.yml never create it.
        (DebugOnly, "AYT Test Airport", "UTC"),
#endif
    ];
}
