using Aero.Shared.Contracts.Tenancy;
using Aero.Flight.Contracts.Responses.Metadatas;
using Aero.Flight.Web.Services.Identity;
using Aero.Flight.Web.Services.Metadatas;

namespace Aero.Flight.Web.Services;

public interface IApiClient
{
    Task<LoginResult?> LoginAsync(string tenantId, string username, string password, CancellationToken ct = default);
    Task<IReadOnlyList<LoginTenant>> GetLoginTenantsAsync(CancellationToken ct = default);

    Task<IReadOnlyList<GateResponse>> GetGatesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<AirlineResponse>> GetAirlinesAsync(CancellationToken ct = default);

    Task<IReadOnlyList<AircraftResponse>> GetAircraftsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<AircraftTypeResponse>> GetAircraftTypesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<RoleDto>> GetRolesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<UserDto>> GetUsersAsync(CancellationToken ct = default);
    Task<UserDto> CreateUserAsync(string username, string password, string? realName, CancellationToken ct = default);
    Task<RoleDto> CreateRoleAsync(string name, string? description, CancellationToken ct = default);
    Task<IReadOnlyList<PermissionDto>> GetPermissionsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<string>> GetRolePermissionsAsync(string roleName, CancellationToken ct = default);
    Task SetRolePermissionsAsync(string roleName, IReadOnlyList<string> permissionCodes, CancellationToken ct = default);
    Task AssignUserRoleAsync(int userId, string roleName, CancellationToken ct = default);
    Task RemoveUserRoleAsync(int userId, string roleName, CancellationToken ct = default);
    Task<bool> DeleteUserAsync(int userId, CancellationToken ct = default);
    Task<bool> DeleteRoleAsync(string roleName, CancellationToken ct = default);
    Task<IReadOnlyList<AuditEntryDto>> GetUserAuditAsync(int userId, CancellationToken ct = default);
    Task<IReadOnlyList<AuditEntryDto>> GetRoleAuditAsync(string roleName, CancellationToken ct = default);
}
