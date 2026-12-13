using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;

namespace Aero.Scanner.DataExchange.TextMessageParserSource;

// A service scope with the tenant resolved, as a request would have it, so the Scanner DbContext points at that tenant's database.
internal sealed class TextMessageParserTenantScopes(IServiceScopeFactory scopeFactory, ITenantStore tenantStore)
{
    /// <summary>A tenant receives parser messages when its catalog entry has both the text parser and the scanner interface.</summary>
    public static bool IsEnabledFor(TenantInfo tenant)
    {
        var interfaces = tenant.TenantInterfaces ?? [];
        return interfaces.Any(i => string.Equals(i.InterfaceCode, TenantInterfaceSettingConst.TextParserInterfaceCodeKey, StringComparison.OrdinalIgnoreCase))
            && interfaces.Any(i => string.Equals(i.InterfaceCode, TenantInterfaceSettingConst.ScannerInterfaceCodeKey, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<IReadOnlyList<string>> EnabledTenantIdsAsync(CancellationToken ct) =>
        [.. (await tenantStore.GetActiveTenantsAsync(ct)).Where(IsEnabledFor).Select(t => t.Id)];

    // Null when the tenant is unknown, inactive, or has no text parser and scanner interface.
    public async Task<AsyncServiceScope?> CreateAsync(string tenantId, CancellationToken ct)
    {
        var tenant = await tenantStore.FindAsync(tenantId, ct);
        if (tenant is null || !tenant.IsActive || !IsEnabledFor(tenant))
            return null;

        var scope = scopeFactory.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant);
        return scope;
    }
}
