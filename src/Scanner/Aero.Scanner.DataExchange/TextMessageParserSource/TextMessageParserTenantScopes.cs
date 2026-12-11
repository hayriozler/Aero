using Aero.Shared.Application.Tenancy;

namespace Aero.Scanner.DataExchange.TextMessageParserSource;

// A service scope with the tenant resolved, as a request would have it, so the Scanner DbContext points at that tenant's database.
internal sealed class TextMessageParserTenantScopes(IServiceScopeFactory scopeFactory, ITenantStore tenantStore)
{
    public async Task<IReadOnlyList<string>> EnabledTenantIdsAsync(CancellationToken ct) =>
        [.. (await tenantStore.GetActiveTenantsAsync(ct)).Where(TextMessageParserSourceOptions.IsEnabledFor).Select(t => t.Id)];

    // Null when the tenant is unknown, inactive, or has no text parser and scanner interface.
    public async Task<AsyncServiceScope?> CreateAsync(string tenantId, CancellationToken ct)
    {
        var tenant = await tenantStore.FindAsync(tenantId, ct);
        if (tenant is null || !tenant.IsActive || !TextMessageParserSourceOptions.IsEnabledFor(tenant))
            return null;

        var scope = scopeFactory.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant);
        return scope;
    }
}
