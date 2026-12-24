# Scanner API contract for the WebApp (after the move to the Shared identity model)

Scanner.Api now uses the Shared identity model: `Aero.Shared.Domain.Identity` User/Role/Permission/RefreshToken/UserRole/RolePermission,
the Shared handlers, `IDataStoreContext`, `IPasswordHasherService` and the Shared `/api/auth` endpoints. Scanner only owns a
`ScannerUserProfile` (UserId, CompanyCode, DisplayName) that links a Shared `User` to a company.

## Wrapping rule

- Wrapped in `ApiResponse<T>` (`requestStartTime, requestFinishTime, httpStatus, traceId, data, pagination, errors`):
  `POST /api/auth/login`, `POST /api/auth/refresh`, and every `/api/users*`, `/api/roles*`, `/api/permissions` endpoint.
  Errors there are `errors: [{ code, message, field }]` with the matching HTTP status (validation failures: 422 from `ApiResult`,
  or 400 `ValidationProblem` from the request-validation filter).
- NOT wrapped (plain JSON, unchanged): `POST /api/auth/logout` (204), `POST /api/auth/change-password` (204/400/401),
  `GET /api/audits/{entityType}?pk=...`, and every other Scanner endpoint (companies, flights, bags, HHT, containers, contracts, dashboard, ...).
- JSON is camelCase (minimal API defaults).

## Login

`POST /api/auth/login`  body `{ "username": "...", "password": "..." }` -> 200 `ApiResponse<LoginResponse>`; 401 on bad credentials.

`LoginResponse` (`Aero.Shared.Contracts.Responses.LoginResponse`):

```
token, expiresAt, userId, username, roles[], timeZone, dateFormat, timeFormat, refreshToken, realName,
claims: { "company_type": "AirportOperator" | "HandlingAgent",
          "company_code": "CELEBI", "company_name": "...", "display_name": "..." }
```

- `claims` is null/absent when the user has no Scanner profile (such a user is denied by every company-scoped policy).
  Keys are constants in `Aero.Scanner.Contracts.Consts.ScannerClaimTypes` (CompanyType, CompanyCode, CompanyName, DisplayName).
- The same four claims are inside the access token. `realName` equals the display name.
- There is no `LoginResponseDto` any more for Scanner; use `LoginResponse` (needs a reference to `Aero.Shared.Contracts`).
  Role names are `Admin`, `ramp-supervisor`, `baggage-agent` (`SystemDefinedRoles`; **Admin changed from `admin` to `Admin`**
  because Shared protects the `Admin` role; always use the constant).
- Access token lifetime is `Jwt:ExpiryMinutes` (15 by default).

`POST /api/auth/refresh` body `{ "refreshToken": "..." }` -> `ApiResponse<LoginResponse>` (same shape, new refresh token; the old one is
revoked on use, so never refresh with the same token twice or in parallel). 401 when invalid.

`POST /api/auth/logout` body `{ "refreshToken": "..." }` (optional) -> 204. `POST /api/auth/change-password` body
`{ "currentPassword", "newPassword" }` (bearer required) -> 204.

## Users (`/api/users`, bearer, policy AirportOrRamp; handling agents only see their own company)

DTO `Aero.Scanner.Contracts.Dtos.ScannerUserDto`: `id, username, displayName, roles[], companyCode, companyName, companyType, isActive, lastLoginAt`.

| Route | Body | Result |
|---|---|---|
| `GET /api/users` | | `ApiResponse<ScannerUserDto[]>` |
| `GET /api/users/{id}` | | `ApiResponse<ScannerUserDto>` / 404 |
| `POST /api/users` | `ScannerCreateUserRequest { username, displayName, password, companyCode, roleNames[] }` | 201 `ApiResponse<ScannerUserDto>`; 400 (company/role), 409 username taken |
| `PUT /api/users/{id}` | `ScannerUpdateUserRequest { displayName, roleNames[], companyCode? }` | `ApiResponse<ScannerUserDto>`; companyCode honoured for airport operators only |
| `DELETE /api/users/{id}` | | 204. Deactivates the user and revokes refresh tokens (no hard delete). 409 for the `admin` user |
| `POST /api/users/{id}/reset-password` | `Aero.Shared.Contracts.Requests.AdminResetPasswordRequest { newPassword }` | 204 |
| `GET /api/users/{id}/audit` | | `ApiResponse<AuditEntryResponse[]>` (Shared) |

The Scanner types are `ScannerCreateUserRequest`, `ScannerUpdateUserRequest`, `ScannerUserDto` in `Aero.Scanner.Contracts`.
Do not use `Aero.Shared.Contracts.Requests.CreateUserRequest/UpdateUserRequest` or `Shared.Contracts.Dtos.UserDto` for Scanner calls
(they have no company fields). The Scanner copies `CreateUserRequest`, `UpdateUserRequest`, `AdminResetPasswordRequest` were removed from
`Aero.Scanner.Contracts.Requests`. Handling agents cannot assign the Admin role or create users for another company.

## Roles and permissions (bearer, read: AirportOrRamp, write: AirportOperator)

Shared contracts. Scanner `RoleDto`/`PermissionDto` (with display names, groups, user counts) no longer exist.

| Route | Body | Result |
|---|---|---|
| `GET /api/roles` | | `ApiResponse<RoleResponse[]>` (`name, description, createdAt, createdBy, updatedAt, updatedBy`) |
| `GET /api/roles/{name}` | | `ApiResponse<RoleResponse>` / 404 |
| `POST /api/roles` | `{ name, description }` (`CreateRoleCommand`) | 201 `ApiResponse<RoleResponse>`; 409 exists |
| `PUT /api/roles/{name}` | `{ description }` (the body `name` is ignored, the route wins) | `ApiResponse<RoleResponse>` |
| `DELETE /api/roles/{name}` | | 204; 409 for `Admin` |
| `GET /api/roles/{name}/permissions` | | `ApiResponse<string[]>` (permission codes) |
| `PUT /api/roles/{name}/permissions` | `Aero.Shared.Contracts.Requests.SetPermissionsRequest { permissionCodes[] }` | 204 |
| `GET /api/permissions` | | `ApiResponse<{ code, description }[]>` (read-only list: `user.view/create/update/delete`, `role.view/create/update/delete`) |

There is no create/update/delete permission endpoint any more (permissions are code constants in Shared). Known Shared limitation: the
Shared `SetRolePermissionsCommandHandler` currently removes the existing permissions but does not add the new ones (the add loop is commented out
in Shared), and it rejects the `Admin` role. Seeded: Admin has all permissions, `ramp-supervisor` has `user.view`, `user.create`, `user.update` and `user.delete`.

## Audit

`GET /api/audits/{entityType}?pk=<json>` is the Shared endpoint (unwrapped `AuditEntryDto[]`:
`id, action, snapshot, timestamp, changedBy`). `entityType` is the entity class name and `pk` the primary key JSON, e.g.
`{"Id":5}` for a user. Served types (`AuditHistoryEndpoints`), everything else is 404:

- `Company`, `AirlineHandlingContract`: Admin.
- `User`, `HandheldTerminal`: Admin, RamSupervisor.
- `DepartureFlight`, `ArrivalFlight`, `AirlineClassMap`, `ArrivalDayOffset`, `ContainerType`, `ContainerTypeClass`,
  `FlightStatusMap`, `ResourceStatusMap`: any signed-in role.

Without the Admin role, the history of a user, terminal or flight is served only for a record of the caller's company
(404 otherwise, also for a deleted record), and `pk` must be exactly `{"Id":n}`. The values of the `ExitPassword` and
`DeviceKey` settings are recorded as `***`. `/api/users/{id}/audit` is the wrapped shortcut for users.

## Breaking changes summary

- Login response shape and wrapping (see above); company data is in `claims`, not in top-level fields.
- Role name `admin` -> `Admin`.
- User routes: new request/DTO types, wrapped results, DELETE deactivates, `isActive` added, role assignment by name list is unchanged.
- Role/permission endpoints now Shared shapes and wrapped; permission CRUD removed.
- Seeded accounts only exist when `Seed:InitialPassword` is configured (set in `appsettings.Development.json`); dummy flights only in Development.
- Config: Scanner.Api validates tokens with `Jwt:Key`, `Jwt:Issuer` (`aeroscan`), `Jwt:Audience` (`aeroscan-clients`) like the other Shared hosts;
  `Jwt:SigningKey` is no longer read. `Jwt:Key` must be at least 32 bytes and comes from a secret outside Development.
