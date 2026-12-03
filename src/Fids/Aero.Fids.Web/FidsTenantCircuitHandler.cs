using Aero.Fids.Domain.Contracts;
using Aero.Shared.Application.Tenancy;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Aero.Fids.Web;

// A Blazor Server circuit has its own DI scope, which the tenant middleware in Program.cs never sees. Blazor calls
// OnCircuitOpenedAsync before it creates any component, so the tenant is set before a page injects the FidsDbContext.
internal sealed class FidsTenantCircuitHandler : CircuitHandler, IDisposable
{
    private readonly AuthenticationStateProvider _authenticationState;
    private readonly ITenantStore _tenantStore;
    private readonly FidsTenantResolver _resolver;
    private readonly ILogger<FidsTenantCircuitHandler> _logger;

    public FidsTenantCircuitHandler(
        AuthenticationStateProvider authenticationState, ITenantStore tenantStore, FidsTenantResolver resolver,
        ILogger<FidsTenantCircuitHandler> logger)
    {
        _authenticationState = authenticationState;
        _tenantStore = tenantStore;
        _resolver = resolver;
        _logger = logger;
        _authenticationState.AuthenticationStateChanged += OnAuthenticationStateChanged;
    }

    public override async Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken) =>
        await ResolveAsync(await _authenticationState.GetAuthenticationStateAsync(), cancellationToken);

    public void Dispose() => _authenticationState.AuthenticationStateChanged -= OnAuthenticationStateChanged;

    private async void OnAuthenticationStateChanged(Task<AuthenticationState> state)
    {
        try
        {
            await ResolveAsync(await state, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not set the circuit's tenant after the authentication state changed");
        }
    }

    private async Task ResolveAsync(AuthenticationState state, CancellationToken cancellationToken)
    {
        var tenantId = state.User.FindFirst(FidsClaimTypes.Tenant)?.Value;
        if (string.IsNullOrEmpty(tenantId))
            return;

        var tenant = await _tenantStore.FindAsync(tenantId, cancellationToken);
        if (tenant is null || !tenant.IsActive)
        {
            _logger.LogWarning("Circuit for unknown or inactive tenant {TenantId}; the FIDS database is not available", tenantId);
            return;
        }

        await _resolver.ResolveAsync(tenant, cancellationToken);
    }
}
