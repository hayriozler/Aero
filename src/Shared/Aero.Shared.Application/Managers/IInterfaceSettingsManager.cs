namespace Aero.Shared.Application.Managers;

public interface IInterfaceSettingsManager
{
    Task<string?> FindAsync(string tenantId, string key, CancellationToken ct = default);
    // isEncrypted: store the value encrypted with the tenancy key. FindAsync always returns plain text.
    Task SetAsync(string tenantId, string key, string value, bool isEncrypted = true, CancellationToken ct = default);
    void Invalidate();
}
