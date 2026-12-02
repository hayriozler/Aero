# Status re-check: Shared, Aspire and security (old report: shared-security.md, 2026-11-30)

> Update, 2026-12-02 (evening): **H7 (role-permission save) is FIXED**: `SetRolePermissionsCommandHandler` validates the codes against the Permission table, applies the difference and returns a `SetRolePermissionsResult`; all three endpoints map it. Seven tests in `Aero.Fids.Tests`. Still open from this report: the audit endpoint that Scanner maps (N1), login rate limiting and session revocation (H5, H6), `Jwt__Key` for `flight-api` in the AppHost (C2), the deny-list for extra claims (N2).

> Update, later on 2026-12-02: **H3 (client-token) is now FIXED** and the Fids half of **H4** (service name and `flightApi` reference) is fixed. `ClientTokenCommandHandler` was rewritten (it used empty `JwtOptions` and could never issue a token), `ClientAppRoles` maps `Aero.Fids` to the seeded `FidsService` role, and `MapClientTokenEndpoint()` is mapped in `Flight.Api`. Unknown clients get a token with no roles. The AppHost still passes no `Jwt__Key` to `flight-api` (C2), and H7 (`SetRolePermissionsCommandHandler`) is unchanged.

Re-check on 2026-12-02 of the working tree (including uncommitted edits). Read-only: nothing was built or run, so runtime effects are [unconfirmed]. Paths are the new `src/...` paths.

## Summary
- FIXED 4 (C1, H1, H2, Leftovers: Aero.Host and legacy Migrations). STILL OPEN 16 (H3, H5, H6, H7, M2, M3, M4, M5, M6, M8, M9, L1, L2, L3, L4, L9). CHANGED 9 (C2, H4, M1, M7, L5, L6, L7, L8, L10). CANNOT TELL 1 (squashed migrations on the old volume). NEW 7 (N1-N7).
- Top 3 still to do:
  1. Add login rate limiting, lockout and session revocation on password change/reset (H5, H6); validators for LoginRequest/RefreshRequest/ChangePasswordRequest (the filter silently passes without them).
  2. Restore the `SetRolePermissionsCommandHandler` insert loop (H7), and map the `client-token` endpoint with a working handler (H3). Pass `Jwt__Key` to `flight-api` and fix the Fids `https+http://api` name (C2/H4).
  3. Lock down the Shared audit endpoint that Scanner now maps (N1): any Scanner role can read any audit table.

---

## Critical

### C1. Any signed-in user can make themselves Admin: FIXED
Every user and role endpoint now carries a permission policy.
- `src/Flight/Aero.Flight.Api/Endpoints/Identities/UserEndpoints.cs:21-105`: each of GET/POST/PUT/DELETE, `POST {userid}/roles` (line ~67) and `DELETE .../roles/{roleName}` has `.RequireAuthorization(Permissions.UserManage)`.
- `src/Flight/Aero.Flight.Api/Endpoints/Identities/RoleEndpoints.cs:14-118`: every endpoint, including `PUT /{name}` and `PUT /{roleName}/permissions`, has `Permissions.RoleManage`; `/api/permissions` too.
- Same in `src/Fids/Aero.Fids.Web/Endpoints/Identities/UserEndpoints.cs:26-111` and `RoleEndpoints.cs:22-118`.
Residual: the policy is per endpoint, not on the group, so a new endpoint added to the group only needs `RequireAuthorization()` to be open to any signed-in user. No integration test was found that calls each identity endpoint with a permissionless token (the new `tests/` projects were not read in depth). Low.

### C2. Flight API JWT signing key is committed: CHANGED
- Fixed: `src/Flight/Aero.Flight.Api/appsettings.json:9-13` no longer has `Jwt:Key`. `AddSharedAuth` now has `ValidateOnStart` with a 32-byte minimum (`src/Shared/Aero.Shared.WebUtilities/DependencyInjections/AuthServiceCollectionExtensions.cs:140-146`), and `Flight.Api/Program.cs:50` throws if the key is missing.
- Still open: the old key is in git history (it was never rotated as far as the repo shows; [unconfirmed] whether the deployed value was changed). `src/Aspire/Aero.AppHost/AppHost.cs:73-80` passes no `Jwt__Key` to `flight-api` (only `fids-service` gets `fidsJwtKey`, line 94). Under the AppHost, `flight-api` now fails at startup unless the Flight.Api user secret (`UserSecretsId d57c355b-...`) supplies a key. Fix: add a secret parameter `flight-jwt-key` and `.WithEnvironment("Jwt__Key", ...)`.

---

## High

### H1. FIDS auth not functional end to end: FIXED
- Cookie sign-in exists: `src/Fids/Aero.Fids.Web/Endpoints/Identities/CookieAuthEndpoints.cs:18-66` (`POST /login` reads the tenant from the form, resolves the tenant, runs `LoginCommand`, calls `SignInAsync`). `Pages/Login.razor:31-32` posts the matching form with an antiforgery token.
- JWT bearer is registered and selected by header: `src/Fids/Aero.Fids.Web/Program.cs:45-72`.
- Anonymous `/api/fids-auth/*` take the tenant from `X-Tenant-Id` (`Program.cs:146-155`), resolved before the DbContext through `FidsTenantResolver` (`src/Fids/Aero.Fids.Web/FidsTenantResolver.cs:12-17`).
Runtime behaviour [unconfirmed]. Remaining gaps are logged as H5 (no throttling) and L4 (no `IsActive` check).

### H2. Nothing provisions the FIDS tenant database setting: FIXED
`src/Fids/Aero.Fids.Migrations/Program.cs:55-58` sets `InterfaceSettingKeys.FidsConnectionString` per active tenant, then migrates and seeds. `AppHost.cs:84-90` makes `fids-migrations` wait for both `tenantMigrations` and `flightMigrations`. The `TenantInterface` row is no longer written, but nothing reads it (`grep TenantInterface` finds only the model and context).

### H3. FIDS-to-Flight service login endpoint no longer exists: STILL OPEN
- `src/Fids/Aero.Fids.Application/Flights/FlightBoardBootstrapper.cs:111` still posts to `/{tenantId}/api/auth/client-token`.
- `src/Shared/Aero.Shared.WebUtilities/EndPoints/AuthEndpoints.cs:28-53` maps only login, refresh, change-password, logout. No other file maps `client-token`.
- `src/Shared/Aero.Shared.Application/Handlers/Logins/ClientTokenCommandHandler.cs:19-22` still builds `new JwtOptions { }` (empty key, null `User`). It would throw in `JwtTokenService.GenerateToken` (`Encoding.UTF8.GetBytes("")` gives an empty HMAC key, and `jwtOptions.User.Id` is a NullReferenceException). Still registered at `src/Flight/Aero.Flight.Application/DependencyInjectionService.cs:83`.
Fix as in the old report; with the new `IOptions<JwtOptions>` pattern from `LoginSession` the handler can take `IOptions<JwtOptions>` and the service principal needs a `GenerateToken` overload without `User`.

### H4. AppHost resource names do not match service discovery names: CHANGED
- Fixed for Flight.Web: `src/Flight/Aero.Flight.Web/Program.cs:49` now uses `https+http://flight-api`, matching `AppHost.cs:73`.
- Still open for Fids: `src/Fids/Aero.Fids.Web/Program.cs:117` uses `https+http://api` and the `fids-service` resource (`AppHost.cs:91-97`) has no `.WithReference(flightApi)`. Flight board bootstrap cannot resolve the API.

### H5. Login has no brute-force protection: STILL OPEN
- No `AddRateLimiter` in any Flight/Fids/Shared/Scanner host (`grep` finds it only in `src/Gateway/Aero.Gateway/Program.cs:106,152`; the Gateway is not in the AppHost and has no route using the `api` limiter checked here).
- No lockout. `CreateUserCommandValidator.cs:11` still `MinimumLength(6)`; `FidsUserService.cs:22,50` also 6.
- `LoginCommandHandler.cs:20-21` returns before hashing when the user is missing or inactive: timing still distinguishes unknown users.
- New surface: the Fids cookie `POST /login` (`CookieAuthEndpoints.cs:18`) is also unthrottled.

### H6. Password change and admin reset leave sessions alive; new password not validated: STILL OPEN
- `AuthEndpoints.cs:97-101` (`ChangePassword`) updates the hash and saves; no refresh token revocation. `FidsUserService.cs:48-54,62-65` and the shared `UpdateUserCommandHandler` do not revoke on reset or deactivation either.
- `EndPointValidationFilter.cs:11-13` still passes through when no validator exists. Request validators for `LoginRequest/RefreshRequest/ChangePasswordRequest` exist only in `src/Scanner/Aero.Scanner.Api/Validators/AuthValidators.cs:6,15,24`, so Flight and Fids still run unvalidated requests (`ChangePasswordRequest.NewPassword` can be empty; null yields a 500).

### H7. `PUT /api/roles/{name}/permissions` deletes every permission and adds none: STILL OPEN
`src/Shared/Aero.Shared.Application/Handlers/RolePermissions/SetRolePermissionsCommandHandler.cs:17-25`: lines 21-23 (insert loop) are still commented out. Added guard at lines 13-15 protects the `Admin` role only.

---

## Medium

### M1. Refresh token rotation: CHANGED
- Fixed: the race. `RefreshTokenCommandHandler.cs:24-29` now claims the token with a conditional `ExecuteUpdateAsync(... RevokedAt == null)` and returns null when 0 rows changed. It also checks `User.IsActive` (line 21).
- Still open: no reuse detection (a revoked token returns 401 with its descendants intact); the `ExpiresAt` condition is not in the claim update (`IsActive` is checked on the loaded row only); no index on `TokenHash` for Flight or Fids (`grep TokenHash` in the two snapshots shows the column at `AeroFlightDbContextModelSnapshot.cs:3729` and `FidsDbContextModelSnapshot.cs:282` with no index; only Scanner has `IsUnique`, `IdentityConfigurations.cs:105`); no purge job.

### M2. Account expiry fields never enforced: STILL OPEN
`LoginCommandHandler.cs:20-21` checks `IsActive` only. `ExpirationDate`, `PasswordExpirationDate`, `MultipleLoginsAllowed` (`src/Shared/Aero.Shared.Domain/Identity/User.cs:10-12`) are read only into DTOs. Every login still revokes all other sessions (`LoginCommandHandler.cs:27-29`).

### M3. Lower-casing the username locks out mixed-case FIDS users: STILL OPEN
`LoginCommandHandler.cs:16-18` lower-cases. FIDS column is plain `varchar` (`src/Fids/Aero.Fids.Infrastructure/Persistence/FidsDbContext.cs:28-29`, no `citext`); `FidsUserService.cs:25,31` stores as typed. Flight remains `citext` (`UserConfiguration.cs:18`).

### M4. Audit support missing or broken for FIDS and roles: STILL OPEN
- FIDS maps no `UserAudit` and registers no interceptor (`grep UserAudit|AuditInterceptor` in `src/Fids` finds nothing), yet `src/Fids/Aero.Fids.Web/Endpoints/Identities/UserEndpoints.cs:105-111` exposes `/{id}/audits`, backed by `AuditQueryHandler<User, UserAudit>` (`UserManagementServiceCollectionExtensions.cs:40`).
- `AuditQueryHandler.cs:16` still `int.Parse(query.Id)`. Flight `RoleEndpoints.cs:113-118` passes a role name, so it throws `FormatException`; Fids `RoleEndpoints.cs:112` routes `/{id:int}/audit` while the query takes a name.

### M5. Audit interceptor not atomic, `UserRole` loses actor: STILL OPEN
`AuditInterceptor.cs:72-98` second `SaveChangesAsync` after commit, only the async override. `DataStoreContext.cs:28-53` still defaults `CreatedBy`/`UpdatedBy` to `"SYSTEM"` for `IAuditable` entities the interceptor does not stamp.

### M6. Options and middleware defects: STILL OPEN
- `src/Shared/Aero.Shared.Domain/SlowRequestOptions.cs:8-9`: `Threshold` is still a get-only property never set, so it is zero; `SlowRequestMiddleware.cs:24` compares against it.
- `src/Shared/Aero.Shared.WebUtilities/Middlewares/ExceptionHandlingMiddleware.cs:61` still writes `ex.Message` as `Detail` in all environments.

### M7. JWT configuration unvalidated and partly ignored: CHANGED
- Fixed: `ValidateOnStart` with key length, issuer, audience, expiry range (`AuthServiceCollectionExtensions.cs:140-146`); `ExpiryMinutes` is now honoured (`LoginSession.cs:35` passes `settings.ExpiryMinutes`, so Flight tokens last 480 minutes and match the Flight.Web cookie, `Flight.Web/Program.cs:31`); `LoginSession` takes `IOptions<JwtOptions>` and builds the per-call options, so the revoke-then-fail ordering matters less (the key is validated at startup).
- Still open: `JwtOptions` still carries `User`, `TenantId`, `ExtraClaims` (`src/Shared/Aero.Shared.Domain/JwtOptions.cs:11-16`); each host (`Flight.Api/Program.cs:51-63`, `Fids.Web/Program.cs:59-72`, `Scanner.Api/Extensions/InstallServices.cs:27-43`) still writes its own `AddJwtBearer` with the default 5 minute `ClockSkew`; Flight.Api reads `Jwt:Key` itself (`Program.cs:50`) so the two validations can drift; the Fids bearer parameters (`Program.cs:70`) fall back to an empty key if `Jwt:Key` is missing, but `ValidateOnStart` now stops startup first.

### M8. Flight migration run overwrites tenant records every time: STILL OPEN
`src/Flight/Aero.Flight.Migrations/Program.cs:62-63` hard-codes `ayt` and `saw` and calls `UpsertAsync` (default `isActive: true`); `src/Shared/Aero.Shared.Infrastructure/Tenancy/TenantProvisioner.cs:22-27` updates an existing row. `ForTenant` still reuses the root credentials.

### M9. Standard resilience handler retries unsafe methods: STILL OPEN
`src/Aspire/Aero.ServiceDefaults/Extensions.cs:31` `http.AddStandardResilienceHandler()` with no `DisableForUnsafeHttpMethods()`.

---

## Low

| ID | Status | Evidence / what is left |
|---|---|---|
| L1 PBKDF2 | STILL OPEN | `src/Shared/Aero.Shared.Infrastructure/Services/PasswordHasherService.cs:10` still `100_000`, no version in the format. |
| L2 Sensitive logging | STILL OPEN | Flight and Fids factories now `#if DEBUG` (`AeroFlightDbContextFactory.cs:14-15`, `FidsDbContextFactory.cs:12-13`, `Flight.Infrastructure/DependencyInjection.cs:41-45`) but still build-flavour gated. `src/TextMessageParser/.../Program.cs:44-45` and `src/Scanner/Aero.Scanner.Api/Program.cs:47-48` enable it unconditionally. Scanner now stores identity data in the same context, so password and refresh-token hashes are logged. |
| L3 CORS | STILL OPEN | `Fids.Web/Program.cs:89-91` renamed to `PublicBoardClients` but `UseCors` (line 139) is still global: any origin on the auth and admin endpoints too. No credentials allowed, so impact stays low. |
| L4 Tenant handling | STILL OPEN | Fids middleware `Program.cs:152-155` and cookie login `CookieAuthEndpoints.cs:38-41` do not check `tenant.IsActive`. Flight `TenantResolutionMiddleware.cs:14-19` still returns 404 for unknown/inactive and runs before authentication (enumeration). No `FallbackPolicy` anywhere. |
| L5 Stale migrations assembly name | CHANGED | Flight context now uses `"Aero.Flight.Migrations"` (`Flight.Infrastructure/DependencyInjection.cs:37`). Still `"AeroFlight.Migrations"` at `Fids.Infrastructure/Persistence/FidsDbContextFactory.cs:11`, `Flight.Infrastructure/Persistence/AeroFlightDbContextFactory.cs:13`, `TenantCatalogServiceCollectionExtensions.cs:26`. |
| L6 DI | CHANGED | Fixed: sync-over-async in Fids (replaced by `FidsTenantResolver`); Flight no longer registers auth twice (no auth registration in `AddFlightInfrastructure`). Open: `AddUserManagement` still uses `Add` for handlers and `AddSingleton<IAuthorizationPolicyProvider>` (`UserManagementServiceCollectionExtensions.cs:29-40`) while `Flight.Api/Program.cs:68-69` registers the same provider and handler itself, so they are registered twice if both run. |
| L7 Dead code (AuditEndpoints) | CHANGED | No longer dead: `src/Scanner/Aero.Scanner.Api/Program.cs:104` maps it. See N1. `ClientTokenCommandValidator` still unused until H3. |
| L8 Gateway | CHANGED | Gateway moved to `src/Gateway/Aero.Gateway`. Policy names `ScannerPolicy`/`SharedPolicy` in `appsettings.json:31-66` are still not registered; `Program.cs:72-102` registers `ScannerJwt/FlightJwt/FidsJwt` with inverted `IsNullOrEmpty` conditions for Scanner and Flight and registers `FidsJwt` twice. Issuer defaults (`fids-issuer`, `flight-issuer`, `scanner-issuer`) do not match the services (`AeroFids`, `AeroFlight`, `aeroscan`). Still not in the AppHost. [unconfirmed at startup] |
| L9 Committed value | STILL OPEN | `src/Scanner/Aero.Scanner.Mobile/appsettings.json:4` `"ExitPassword": "1234"`. |
| L10 Aspire | CHANGED | `fids-service` now has `WaitFor(rabbitmq)` (`AppHost.cs:96`). Still: `flight-api` has no `WaitFor(rabbitmq)` (line 73-80, reference only); no `WithHttpHealthCheck`; `flight-api` still references `flightDb`; ServiceDefaults has no Npgsql/EF tracing. |

## Leftovers
- `Aero.Host/` and the legacy `Migrations/` project: FIXED. Neither directory exists at the repo root any more (`ls`), and `Aero.slnx` references the new `src/...Migrations` projects. The demo display clients seeding question from the old report is not re-checked here.
- Squashed `InitialCreate` migrations on the persistent `aeroflight-postgres-data` volume: CANNOT TELL (needs the database).

## Checked and still sound
`ILoginClaimsProvider` is optional (`IEnumerable<ILoginClaimsProvider>` in `LoginSession.cs:16`); Flight and Fids register none so their tokens are unchanged. Refresh re-runs the providers, so Scanner claims are recomputed on refresh. The Fids cookie login rejects open redirects (`CookieAuthEndpoints.cs:69-72`). `ScannerLoginClaimsProvider` returns no claims for users without a profile, so company policies deny them. AES-GCM, PBKDF2 compare and hashed refresh tokens are unchanged.

---

## NEW problems

| ID | Severity | Where | Problem | Fix direction |
|---|---|---|---|---|
| N1 | Medium | `src/Shared/Aero.Shared.WebUtilities/EndPoints/AuditEndpoints.cs:26-45`, mapped at `src/Scanner/Aero.Scanner.Api/Program.cs:104`; policy `ScannerPolicies.AnyRole` registered at `InstallServices.cs:72-75` | The Scanner's own audit endpoints were deleted and this shared one is used instead. Any Admin, RamSupervisor or BaggageAgent (any company, including handling agents) can read the audit snapshot of any entity type by raw primary-key JSON, with no company scoping and no permission. Audit snapshots include user rows. The same-name `AnyRole` constant is a coupling by string (`ScannerPolicies.cs:9`). | Require `AirportOperator`/a permission on the group, scope or whitelist entity types, and use a policy constant from Shared instead of a duplicated name. |
| N2 | Low | `src/Shared/Aero.Shared.Application/Handlers/Logins/LoginSession.cs:24-27` and `JwtTokenService.cs:25-29` | `ExtraClaims` are added after `sub`, `tenant` and before `role`, with no deny-list. A provider could add or override `sub`, `tenant` or `role` claims (duplicates are kept as extra claims, so a second `role` or `tenant` value is added). Today only the Scanner provider exists and it uses its own claim names. | Reject reserved claim types (`sub`, `jti`, `tenant`, `role`, `unique_name`) in `LoginSession`. |
| N3 | Low | `src/Scanner/Aero.Scanner.Api/appsettings.Development.json:8-14` | Committed development JWT key and seed password `Admin@12345` for Scanner. Development only, but the same file pattern was C2 for Flight. Fine as long as the Development environment is never used outside a laptop; the key is 54 characters so it passes validation. | Move to user secrets or an Aspire parameter. |
| N4 | Low | `src/Scanner/Aero.Scanner.Api/Extensions/InstallServices.cs:27-43` | Scanner has its own `AddJwtBearer` that reads `Jwt:Key` directly (throws on null) and does not use `AddSharedAuth`'s validated options unless the host also calls it [not verified in `Program.cs`]. Same drift risk as M7. | One shared bearer setup from `JwtOptions`. |
| N5 | Low | `src/Fids/Aero.Fids.Web/Program.cs:54-57` | The cookie scheme forwards to JWT whenever any `Authorization: Bearer` header is present. A request with a bad bearer token on a cookie-only Blazor page is rejected as unauthenticated rather than falling back to the cookie. Minor, but surprising for the admin UI behind a proxy that adds headers. | Forward only for `/api/` paths. |
| N6 | Low | `src/Fids/Aero.Fids.Web/Endpoints/Identities/CookieAuthEndpoints.cs:48-54` | Cookie sign-in copies roles only; it ignores the permissions model that `PermissionAuthorizationHandler` resolves per request from roles (that works), but the cookie lives 8 hours (`Program.cs:52`) with no refresh/revocation tie to the user. A deactivated or role-stripped user keeps cookie access for up to 8 hours (roles come from the cookie, `PermissionAuthorizationHandler.cs:12`). | Validate the user is active in `OnValidatePrincipal`, or shorten the cookie. |
| N7 | Low | `src/Fids/Aero.Fids.Web/Program.cs:148-149` | Anonymous requests to `/api/fids-auth` choose their tenant through the client-controlled `X-Tenant-Id` header; combined with the unthrottled login (H5) this allows per-tenant password guessing and tenant-name probing (a missing tenant just skips resolution and the DbContext then throws, giving a 500 instead of 404/401). | Return 404/401 explicitly when the header names an unknown tenant. |
