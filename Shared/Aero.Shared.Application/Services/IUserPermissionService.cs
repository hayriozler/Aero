namespace Aero.Shared.Application.Services;

public interface IUserPermissionService
{
    Task<IReadOnlySet<string>> GetPermissionsAsync(IReadOnlyCollection<string> roleNames, CancellationToken ct);
}
