# Status re-check: Shared, Aspire, tenancy and security (2026-12-03)

Re-check on 2026-12-03 of every finding in `shared-security.md` (2026-11-30) and the NEW items N1-N7 of the previous status report (2026-12-02), against HEAD `c68ec97` (the working tree has no code changes on top of it). It was a static read: nothing was built, run or tested, so runtime effects are marked [unconfirmed]. I read the code in `src/Shared`, `src/Aspire`, `src/Tenancy` and `git diff 0535272..HEAD` for those folders, plus the host code that uses them (Flight.Api, Fids.Web, Scanner.Api, TextMessageParser.Api, Gateway and the migration projects). Paths are relative to the repository root.

The owner has already decided three things, so they are listed here as by design and not as problems: the shared audit endpoint is open to Scanner roles (N1), the old Flight JWT key in git history will not be rotated for now (C2), and the TextMessageParser endpoints are anonymous and only need `X-Tenant-Id`.

## Summary

- Old findings (37): FIXED 10 (C1, C2, H1, H2, H3, H4, H7, L7, L8, Leftover Aero.Host/legacy Migrations). CHANGED 7 (H6, M1, M7, L2, L5, L6, L10). STILL OPEN 19 (H5, M2, M3, M4, M5, M6, M8, M9, L1, L3, L4, L9, N1 (accepted by the owner), N2, N3, N4, N5, N6, N7). CANNOT TELL 1 (squashed migrations on the old volume).
- NEW: 9 (N8-N16).
- Tenant isolation holds where tokens are used. Flight compares the route tenant with the token's `tenant` claim (`src/Flight/Aero.Flight.Api/Infrastructure/TenantAuthorizationExtensions.cs:14-24`). Fids and Scanner take the tenant only from the signed claim and fall back to `X-Tenant-Id` only for anonymous auth calls (`src/Fids/Aero.Fids.Web/Program.cs:150-152`, `src/Scanner/Aero.Scanner.Api/Tenancy/ScannerTenantMiddleware.cs:14-16`). I found no path where a tenant A token acts on tenant B data.
- Top 3 to do:
  1. Login brute-force protection (H5): no service has a login limiter. The gateway's 300 requests/minute/IP applies to all routes and the services can also be reached directly. Also: unknown users skip PBKDF2, and there is no lockout.
  2. Least privilege for tenant secrets (N8, with M8): every service decrypts and caches every interface's connection string for every tenant, and each one carries the Postgres superuser password from the catalog connection string. The anonymous TextMessageParser API holds the Flight, FIDS and Scanner credentials too.
  3. Scanner signing key and seed password under the AppHost (N3, now Medium): `scanner-api` gets no `Jwt__Key` and runs on the committed development key. Scanner is now multi-tenant, so anyone with the repository can mint an Admin token for any tenant. Also close the gap after deactivation or a password change: Flight and Fids access tokens stay valid for 8 hours (N15).

---

## Critical

| ID | Status | Category | Evidence |
|---|---|---|---|
| C1 Identity endpoints without permission | FIXED | Security | Every endpoint in `src/Flight/Aero.Flight.Api/Endpoints/Identities/UserEndpoints.cs` (8 of 8) and `RoleEndpoints.cs` (9 of 9) has `RequireAuthorization(Permissions...)`, and so does Fids (`src/Fids/Aero.Fids.Web/Endpoints/Identities/UserEndpoints.cs`, `RoleEndpoints.cs`). The groups still use only `RequireAuthorization()` (`UserEndpoints.cs:19`, `RoleEndpoints.cs:25`), so the residual risk (a new endpoint without a policy) is the same as before. |
| C2 Flight JWT key committed / not passed | FIXED | Security | `src/Aspire/Aero.AppHost/AppHost.cs:13` adds the `flight-jwt-key` secret parameter and line 68 passes it as `Jwt__Key` to `flight-api`. `src/Flight/Aero.Flight.Api/appsettings.json:14-18` has no key. By design, the old key in git history is not rotated. |

## High

| ID | Status | Category | Evidence |
|---|---|---|---|
| H1 FIDS auth not functional | FIXED | Bug | The cookie login, the bearer scheme and the `X-Tenant-Id` path are all present: `src/Fids/Aero.Fids.Web/Program.cs:43-70,147-165`, `Endpoints/Identities/CookieAuthEndpoints.cs:18-60`. Runtime behaviour is [unconfirmed]. |
| H2 FIDS tenant DB setting not provisioned | FIXED | Bug | Tenant migrations now write `FIDS.ConnectionString` for each tenant (`src/Tenancy/Aero.Tenant.Migrations/Program.cs:65-68`). `fids-migrations` waits for tenant and flight migrations (`AppHost.cs:81-82`). |
| H3 client-token endpoint missing | FIXED | Bug | Mapped at `src/Flight/Aero.Flight.Api/Program.cs:91`. The handler uses `IOptions<JwtOptions>` (`src/Shared/Aero.Shared.Application/Handlers/Logins/ClientTokenCommandHandler.cs:31-41`). Fids calls it at `src/Fids/Aero.Fids.Application/Flights/FlightBoardBootstrapper.cs:165`. |
| H4 Service discovery names | FIXED | Bug | Fids now uses `https+http://flight-api` (`src/Fids/Aero.Fids.Web/Program.cs:116`), and `fids-service` has `.WithReference(flightApi)` (`AppHost.cs:87`). |
| H5 No login brute-force protection | STILL OPEN | Security | No `AddRateLimiter` exists in Flight, Fids, Scanner or Shared. The only one is in the gateway (`src/Gateway/Aero.Gateway/Program.cs:14-28`): one 300/minute/IP bucket for all routes, and the services have their own endpoints that skip the gateway. `LoginCommandHandler.cs:18-23` returns before PBKDF2 for unknown or inactive users, so timing still reveals valid usernames. There is no lockout. The Fids cookie `POST /login` (`CookieAuthEndpoints.cs:18`) is also unthrottled. |
| H6 Sessions survive password change; requests not validated | CHANGED | Security | Fixed: change-password revokes all refresh tokens in the same save (`src/Shared/Aero.Shared.WebUtilities/EndPoints/AuthEndpoints.cs:128-129`). Fids reset and deactivation revoke them (`src/Fids/Aero.Fids.Application/Users/FidsUserService.cs:47-71`). Shared validators exist for `LoginRequest`, `RefreshRequest` and `ChangePasswordRequest` (`src/Shared/Aero.Shared.Application/Validators/Logins/LoginRequestValidator.cs:6-28`) and are registered in Flight (`Flight.Api/Program.cs:70`), Fids and Scanner (`AddUserManagement`, `UserManagementServiceCollectionExtensions.cs:28`). Still open: the filter still lets a request through when no validator exists; it now only logs a warning once (`EndPointValidationFilter.cs:15-21`). Access tokens are not revoked (see N15), and the password rules differ between endpoints (see N14). |
| H7 Role-permission save | FIXED | Bug | `src/Shared/Aero.Shared.Application/Handlers/RolePermissions/SetRolePermissionsCommandHandler.cs:27-52` validates the codes against the Permission table and applies only the difference. |

## Medium

| ID | Status | Category | Evidence |
|---|---|---|---|
| M1 Refresh rotation | CHANGED | Security | No change since 2026-12-02. The race is fixed (`RefreshTokenCommandHandler.cs:25-29`). There is still no reuse detection, no `ExpiresAt` in the conditional update, and no purge. Flight and FIDS still have no `TokenHash` index (`AeroFlightDbContextModelSnapshot.cs:3729`, `FidsDbContextModelSnapshot.cs:282`); only Scanner has one (`IdentityConfigurations.cs:105`). |
| M2 Account expiry not enforced | STILL OPEN | Security | `LoginCommandHandler.cs:20-21` checks `IsActive` only. `ExpirationDate`, `PasswordExpirationDate` and `MultipleLoginsAllowed` (`src/Shared/Aero.Shared.Domain/Identity/User.cs:10-12`) are still ignored. Every login revokes all other sessions (`LoginCommandHandler.cs:27`). |
| M3 Lower-cased login vs FIDS varchar | STILL OPEN | Bug | `LoginCommandHandler.cs:17` lower-cases the name. The FIDS column is plain `varchar` (`src/Fids/Aero.Fids.Infrastructure/Persistence/FidsDbContext.cs:28-29`), and `FidsUserService.cs:25` stores the name as typed. |
| M4 Audit for FIDS and roles | STILL OPEN | Bug | FIDS still maps no `UserAudit` and registers no `AuditInterceptor` (a grep of `src/Fids` finds only the endpoint), yet `Fids.Web/Endpoints/Identities/UserEndpoints.cs:105-110` uses `AuditQueryHandler<User, UserAudit>`. `AuditQueryHandler.cs:16` still calls `int.Parse`, and Flight passes a role name (`Flight.Api/Endpoints/Identities/RoleEndpoints.cs:113-118`). |
| M5 Audit interceptor not atomic | STILL OPEN | Bug | `src/Shared/Aero.Shared.Infrastructure/Interceptors/AuditInterceptor.cs:72-98` does a second save after the commit and overrides only the async path. `DataStoreContext.cs:29-46` still defaults to `"SYSTEM"`. |
| M6 SlowRequest threshold / exception detail | STILL OPEN | Bug | `src/Shared/Aero.Shared.Domain/SlowRequestOptions.cs:9`: `Threshold` is get-only and always zero, so `SlowRequestMiddleware.cs:26` logs every request with all of its SQL. `ExceptionHandlingMiddleware.cs:51` returns `ex.Message` in every environment. |
| M7 JWT configuration | CHANGED | Best practice | No change since 2026-12-02. `ValidateOnStart` exists (`AuthServiceCollectionExtensions.cs:21-27`). `JwtOptions` still carries `User`, `TenantId` and `ExtraClaims` (`src/Shared/Aero.Shared.Domain/JwtOptions.cs:11-14`), and each host has its own `AddJwtBearer` (`Flight.Api/Program.cs:48-64`, `Fids.Web/Program.cs:57-70`, `Scanner.Api/Extensions/InstallServices.cs:27-46`). Fids still falls back to an empty key (`Fids.Web/Program.cs:68`), but `ValidateOnStart` stops startup first. |
| M8 Migrations overwrite tenant records; root credentials | STILL OPEN | Security | Moved from Flight to tenant migrations. `src/Tenancy/Aero.Tenant.Migrations/Program.cs:44-45,75` upserts `AYT` and `SAW` with `isActive: true` on every run. `TenantProvisioner.cs:29,47` reactivates the tenant and overwrites every setting. Each tenant's database connection string is the catalog connection string with only the database name changed (`Program.cs:52`), so every tenant and every service uses the root Postgres credentials. |
| M9 Resilience retries unsafe methods | STILL OPEN | Bug | `src/Aspire/Aero.ServiceDefaults/Extensions.cs:31`: `AddStandardResilienceHandler()` without `DisableForUnsafeHttpMethods()`. |

## Low

| ID | Status | Category | Evidence |
|---|---|---|---|
| L1 PBKDF2 | STILL OPEN | Security | `src/Shared/Aero.Shared.Infrastructure/Services/PasswordHasherService.cs:10` still uses 100,000 iterations, and the stored format has no version (`:17`). |
| L2 Sensitive logging | CHANGED | Security | It is no longer enabled unconditionally anywhere. Scanner (`Scanner.Api/Program.cs:49-52`) and TextMessageParser (`TextMessageParser.Infrastructure/DependencyInjection.cs:32-35`) now use `#if DEBUG` like Flight (`Flight.Infrastructure/DependencyInjection.cs:42-45`) and Fids (`FidsDbContextFactory.cs:12-13`). It is still tied to the build flavour, not to `IsDevelopment()`. |
| L3 CORS | STILL OPEN | Security | `Fids.Web/Program.cs:88-89` allows any origin, and `UseCors` at line 142 is global, so it covers the auth and admin endpoints too. Credentials are not allowed. |
| L4 Tenant handling | STILL OPEN | Security | Fids still does not check `IsActive`: the middleware (`Fids.Web/Program.cs:156`) and the cookie login (`CookieAuthEndpoints.cs:38-40`). Scanner (`ScannerTenantMiddleware.cs:21`) and TextMessageParser (`TenantHeaderMiddleware.cs:39`) do check it. Flight still returns 404 for an unknown tenant before authentication (`TenantResolutionMiddleware.cs:14-19`), so tenant names can be enumerated. There is no `FallbackPolicy` anywhere. |
| L5 Stale migrations assembly name | CHANGED | Maintainability | The catalog now uses `Aero.Tenant.Migrations` (`TenantCatalogServiceCollectionExtensions.cs:26`). `"AeroFlight.Migrations"` remains in `Fids.Infrastructure/Persistence/FidsDbContextFactory.cs:11` and `Flight.Infrastructure/Persistence/AeroFlightDbContextFactory.cs:13`. |
| L6 DI | CHANGED | Maintainability | Flight no longer calls `AddUserManagement`, so the policy provider is registered only once there (`Flight.Api/Program.cs:66-67`). `AddUserManagement` still uses `Add`, not `TryAdd` (`UserManagementServiceCollectionExtensions.cs:29-40`). New duplicate: `AddTenant` registers `ITenantContext` (`TenantCatalogServiceCollectionExtensions.cs:31`), and Fids (`Program.cs:80`), Scanner (`Program.cs:64`) and Flight (`Flight.Infrastructure/DependencyInjection.cs:30`) register it again. This is harmless today because the type is the same. |
| L7 Dead code | FIXED | Maintainability | `AuditEndpoints` is mapped by Scanner (`Scanner.Api/Program.cs:118`, by design, see N1). `ClientTokenCommandValidator` is used by `MapClientTokenEndpoint` (`AuthEndpoints.cs:68`). |
| L8 Gateway | FIXED | Bug | The gateway only routes and holds no keys (`src/Gateway/Aero.Gateway/Program.cs:9-10`). Every route uses the registered `api` limiter (`appsettings.json:14-40`). The query string is no longer logged (`Program.cs:40-54`), and the gateway is in the AppHost (`AppHost.cs:109-114`). |
| L9 Committed value | STILL OPEN | Security | `src/Scanner/Aero.Scanner.Mobile/appsettings.json:4` `"ExitPassword": "1234"`. |
| L10 Aspire | CHANGED | Best practice | Fixed: `flight-api` no longer references a `flight` database (`AppHost.cs:63-70`). Still open: `flight-api` does not `WaitFor(rabbitmq)` (reference only, line 66); no project has `WithHttpHealthCheck`; ServiceDefaults has no Npgsql or EF tracing and no database or RabbitMQ health checks (`Extensions.cs:54-73,99-106`). |

## Leftovers

| ID | Status | Category | Evidence |
|---|---|---|---|
| Aero.Host and legacy Migrations | FIXED | Maintainability | No change since 2026-12-02; neither directory exists. |
| Squashed migrations on the old volume | CANNOT TELL | Bug | The migrations were reset again: the tenant catalog now has one `20261203093234_InitialCreate`. Runtime migration now uses the default history table through `AddTenant` (`TenantCatalogServiceCollectionExtensions.cs:25-26`). The old runtime used `__MigrationsHistory`. An existing `aeroflight-postgres-data` volume will probably fail with "relation already exists" [unconfirmed]. Tenant ids also changed from `ayt`/`saw` to `AYT`/`SAW`, and the database names to `AYT_AERO_FLIGHT` and so on (`Tenant.Migrations/Program.cs:44-52`). |

## Previous NEW items (2026-12-02)

| ID | Status | Category | Evidence |
|---|---|---|---|
| N1 Shared audit endpoint open to Scanner roles | STILL OPEN (accepted by owner) | Security | `src/Shared/Aero.Shared.WebUtilities/EndPoints/AuditEndpoints.cs:28-29` uses `Policies.AnyRole`, mapped at `Scanner.Api/Program.cs:118`. Since Scanner became multi-tenant, the query runs on the caller's own tenant database (`ScannerTenantMiddleware.cs:14`), so it cannot read across tenants. |
| N2 No deny-list for extra claims | STILL OPEN | Security | `src/Shared/Aero.Shared.Infrastructure/Services/JwtTokenService.cs:29-33` adds the `ExtraClaims` entries without checks. `ClientTokenCommandHandler.cs:40` now also uses them (`client_id`). |
| N3 Scanner committed dev key and seed password | STILL OPEN (raised to Medium) | Security | `src/Scanner/Aero.Scanner.Api/appsettings.Development.json:9,12`. The AppHost passes `Jwt__Key` to `flight-api` and `fids-service` but not to `scanner-api`, and passes no seed password to it (`AppHost.cs:102-107`), so under the AppHost Scanner always signs with the committed key. Scanner is now multi-tenant (`Scanner.Api/Program.cs:58-63`), and the tenant comes from the token claim, so a token minted with that key reaches every tenant's Scanner data. |
| N4 Scanner own `AddJwtBearer` | STILL OPEN | Best practice | `Scanner.Api/Extensions/InstallServices.cs:29-46` reads `Jwt:Key` directly. The host does call `AddSharedAuth` (`Program.cs:68`), so the options are validated at startup, but the two readings can still drift. |
| N5 Cookie forwards to JWT on any bearer header | STILL OPEN | Security | `Fids.Web/Program.cs:52-55`. |
| N6 FIDS cookie lives 8h without revalidation | STILL OPEN | Security | `Fids.Web/Program.cs:50`; roles are read from the cookie (`PermissionAuthorizationHandler.cs:13`); there is no `OnValidatePrincipal`. Refresh tokens are now revoked on deactivation (`FidsUserService.cs:70`), but that does not affect the cookie. |
| N7 FIDS `X-Tenant-Id` gives 500 for unknown tenants | STILL OPEN | Bug | `Fids.Web/Program.cs:150-164`: an unknown tenant skips resolution, and the request goes on to fail in the DbContext. `FidsTenantResolver.cs:15` also leaves the connection string null when the tenant has no FIDS interface. |

---

## New findings

### N8. Every service decrypts every tenant's connection strings for every interface
- Severity: Medium. Category: Security.
- Evidence: `TenantStore` (a singleton, `TenantCatalogServiceCollectionExtensions.cs:28`) loads all tenants, interfaces and settings and decrypts every encrypted value (`src/Shared/Aero.Shared.Infrastructure/Tenancy/TenantStore.cs:42-66`). It keeps them for the life of the process and refreshes them every 5 minutes (`:17,80-81`). Every service gets the same `Tenancy__EncryptionKey` (`AppHost.cs:28,37,47,59,67,80,88,98,106`). The anonymous TextMessageParser API therefore holds the plain Flight, FIDS and Scanner connection strings of every tenant. Each string includes the Postgres superuser password (`Tenant.Migrations/Program.cs:52`, see M8).
- Also: decrypted values keep `IsEncrypted = true` (`TenantStore.cs:64-65`), which invites a second decrypt. `TenantInterfaceSettingInfo` is a positional record (`src/Shared/Aero.Shared.Contracts/Tenancy/TenantInterfaceSettingInfo.cs:3`), so its `ToString()` prints `Value`, and one stray log line would leak the password. Nothing logs it today (I grepped `Log*(` with ConnectionString/Setting).
- Fix: let `AddTenant` take the interface codes a service needs and decrypt only those. Use a separate database role for each tenant and service (M8). Override `ToString` on the setting record, or keep secrets out of records.

### N9. `TenantContext.GetSettingValueAsync` replaces the pinned tenant
- Severity: Low. Category: Bug.
- Evidence: `src/Shared/Aero.Shared.Application/Tenancy/TenantContext.cs:13-20` re-reads the tenant from the store and overwrites `_tenant`. If the cache was reloaded in between and the tenant was removed or failed to decrypt (`TenantStore.cs:74-77`), `_tenant` becomes null and `IsResolved` turns false in the middle of the request. The method also ignores `IsActive`. It is the call the Fids and Scanner resolvers use (`FidsTenantResolver.cs:15`, `ScannerTenantResolver.cs:14`).
- Fix: read from the tenant set by `Set` (the sync `GetSettingValue` already does), and drop the reload or keep it in a local variable.

### N10. A wrong encryption key makes every tenant disappear without failing startup
- Severity: Low. Category: Best practice.
- Evidence: the key is only checked for length (`TenantCatalogServiceCollectionExtensions.cs:18-20`). A decrypt failure is logged and that tenant is skipped (`TenantStore.cs:74-77`), and the empty result is cached for 5 minutes. With a wrong key, Flight, Scanner and TextMessageParser answer 404 "tenant not found" for every tenant, Fids answers 500, and the migration projects stop with "No active tenants". This matters here because nine projects have to get the same key right.
- Fix: fail startup, or report unhealthy, when the catalog has rows and none of them decrypt.

### N11. TextMessageParser migrations do not wait for tenant migrations to finish
- Severity: Low. Category: Bug.
- Evidence: `AppHost.cs:41` uses `.WaitFor(tenantMigrations)`, while every other migration project uses `WaitForCompletion` (`:60,81,100`). On a fresh volume it can read the catalog before `AYT`/`SAW` exist and exit with code 1 (`TextMessageParser.Migrations/Program.cs:34-38`) [unconfirmed].
- Fix: `.WaitForCompletion(tenantMigrations)`.

### N12. Loose ends in the tenant migrations project
- Severity: Low. Category: Maintainability.
- Evidence: the design-time factory uses history table `MigrationHistory` (`src/Tenancy/Aero.Tenant.Migrations/TenantDbContextOptionsFactory.cs:10`), but the runtime path uses the default table through `AddTenant` (`TenantCatalogServiceCollectionExtensions.cs:25-26`), so `dotnet ef database update` and the AppHost run track different tables. `UseTenantNpgsql` is unused (`TenantMigrationsConfiguration.cs:11-13`). `Program.cs:29` resolves the scoped `TenantDbContext` from the root provider, which throws if scope validation is on (Development environment) [unconfirmed]. The project now references `Aero.Shared.WebUtilities` (`Aero.Tenant.Migrations.csproj:24`) only to get `AddTenant`, which pulls ASP.NET into a console migrator.
- Fix: use one options builder for both paths, create a scope or use the factory, and move `AddTenant` to `Aero.Shared.Infrastructure`.

### N13. `TenantInterfaceSettingConst` is in Contracts but declares the Domain namespace
- Severity: Low. Category: Maintainability.
- Evidence: `src/Shared/Aero.Shared.Contracts/Tenancy/TenantInterfaceSettingConst.cs:1` declares `namespace Aero.Shared.Domain;`. This breaks the CLAUDE.md rule that folders and namespaces match, and makes `using Aero.Shared.Domain;` resolve to a Contracts type.
- Fix: `namespace Aero.Shared.Contracts.Tenancy;`.

### N14. Password and request validation rules differ per path
- Severity: Low. Category: Security.
- Evidence: change-password requires 8 characters (`LoginRequestValidator.cs:25`), but creating a user needs only 6 (`CreateUserCommandValidator.cs:11`), and so do Fids create and reset (`FidsUserService.cs:22,50`). Scanner registers both the Shared validators (`AddUserManagement`, `Scanner.Api/Program.cs:69`) and its own (`Program.cs:74`). `GetService` returns the last one registered, so Scanner's weaker `LoginRequest`/`ChangePasswordRequest` validators win (`Scanner.Api/Validators/AuthValidators.cs:6-27`): they have no maximum lengths and no "new must differ" rule. The filter still lets requests through when no validator is registered (`EndPointValidationFilter.cs:15-21`).
- Fix: one shared password rule used by create, reset and change; delete the Scanner duplicates; make the filter fail when no validator is registered.

### N15. Access tokens outlive revocation by up to 8 hours
- Severity: Medium. Category: Security.
- Evidence: Flight access tokens last 480 minutes (`Flight.Api/appsettings.json:17`), and Fids has no `ExpiryMinutes`, so it gets the 480-minute default (`JwtOptions.cs:10`, `Fids.Web/appsettings.json:14-17`). The H6 fix revokes only refresh tokens, so after a password change, reset or deactivation, a stolen or still-held access token keeps working for up to 8 hours. No bearer setup checks the user on each request (`Flight.Api/Program.cs:51-64`). Change-password itself does not check `user.IsActive` (`AuthEndpoints.cs:119-120`).
- Fix: shorter access tokens with refresh (Flight.Web would need to store the refresh token), or a security-stamp claim checked in `OnTokenValidated`, and the same check for the Fids cookie (N6).

### N16. Cancellation not passed in tenant resolution and permission checks
- Severity: Info. Category: Best practice.
- Evidence: `ScannerTenantResolver.ResolveAsync` takes no token (`src/Scanner/Aero.Scanner.Api/Tenancy/ScannerTenantResolver.cs:11-14`; called at `ScannerTenantMiddleware.cs:29`), and `PermissionAuthorizationHandler` queries with `CancellationToken.None` (`src/Shared/Aero.Shared.Infrastructure/Authorization/PermissionAuthorizationHandler.cs:17`). Database work continues after the client disconnects. This is minor, but the permission query runs on every protected request.
- Fix: pass `HttpContext.RequestAborted`. The handler can get it from `context.Resource as HttpContext`.

## Checked and sound
- AES-256-GCM with a random 12-byte nonce, and a 32-byte key check (`ConnectionStringProtectorService.cs:13-41`, `TenantCatalogServiceCollectionExtensions.cs:18-20`). The provisioner encrypts only flagged values, and the AppHost passes the connection strings as plain values (`TenantProvisioner.cs:42`).
- The login revocation and the new refresh token are now saved in one `SaveChangesAsync` (`RefreshTokenRevoker.cs:8-18`, `LoginSession.cs:46-48`), so a signing failure no longer leaves the user logged out.
- Client-token: the secret is compared in fixed time, and the tenant comes from the route (`ClientAppManager.cs:13-22`, `ClientTokenCommandHandler.cs:22`). The synthetic principal has id 0, so `/change-password` with a client token returns 401 (`AuthEndpoints.cs:119-120`).
- `BeginTenantScope` logs only the tenant id (`TenantLoggingExtensions.cs:9-10`). ServiceDefaults exports scopes (`Extensions.cs:51`), so tenant ids reach OpenTelemetry, which is the intent. The migration logs name the setting key, not its value.
- Singleton and scoped lifetimes in the shared registrations are consistent: the singletons `TenantStore` and `TenantProvisioner` use only `IDbContextFactory` and `TimeProvider`, and `ClientAppManager` and `TenantContext` are scoped. The Fids multi-tenant singletons look up the tenant per call through `GetRequiredSettingValueAsync`, which checks `IsActive` (`TenantSettingExtensions.cs:21-29`).
