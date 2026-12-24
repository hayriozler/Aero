namespace Aero.Shared.Contracts.Tenancy;

public sealed record LoginTenant(string Id, string Name);

public static class LoginTenantChoice
{
    // The tenant a login screen can pick without asking: only when exactly one is offered.
    public static string? Single(IReadOnlyList<LoginTenant>? tenants)
        => tenants is [{ Id.Length: > 0 } only] ? only.Id : null;
}
