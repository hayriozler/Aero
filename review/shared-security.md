# Security and architecture review: Shared, Host, ServiceDefaults, Aero.Host, Migrations

Static reading of the working tree (including uncommitted changes). Nothing was built, run or tested, so every runtime effect below is inferred from the code. User secrets were not read. Consumers of the shared code (Flight.Api, Fids.Web, Flight.Web, Gateway) were read where needed to confirm behaviour.

Paths are relative to `D:\SourceCodes\Z&M\Aero`.

---

## Critical

### C1. Any signed-in user can make themselves Admin
- `Flight/Aero.Flight.Api/Endpoints/Identities/UserEndpoints.cs:19, 40-53, 55-66, 68-77, 79-88`
- `Flight/Aero.Flight.Api/Endpoints/Identities/RoleEndpoints.cs:46-59, 61-77`
- Same pattern: `Fids/Aero.Fids.Web/Endpoints/Identities/UserEndpoints.cs:40-88`

The groups only call `.RequireAuthorization()`. `POST /api/users`, `PUT /api/users/{id}`, `POST /api/users/{userid}/roles`, `DELETE /api/users/{userId}/roles/{roleName}`, `POST /api/roles` and `PUT /api/roles/{name}` have no permission policy. The handlers do not check the caller either (`AssignUserRoleCommandHandler.cs` only protects the target named "admin").

Attack: the seeded `viewer` account logs in, calls `POST /{tenant}/api/users/{ownId}/roles` with `{"roleName":"Admin"}`, logs in again and holds every permission. It can also create accounts and strip roles from other users.

In Fids.Web this is latent today because nobody can sign in (H1), and becomes live as soon as login is fixed.

Fix: put `RequireAuthorization(Permissions.UserManage)` / `RoleManage` on the group, not on individual endpoints. Add an integration test that calls every identity endpoint with a token that has no permissions.

### C2. Flight API JWT signing key is committed
- `Flight/Aero.Flight.Api/appsettings.json:10` (a non-empty key is there; one commit in history)
- `Host/AppHost.cs:77-84` passes no `Jwt__Key` to `flight-api`, unlike `fids-service` (line 93)

Anyone with repository access can sign an HS256 token with any `sub`, `role=Admin` and any `tenant` claim. That passes validation (`Flight.Api/Program.cs:49-62`), the permission handler and the tenant filter, for every tenant.

Unconfirmed: a local user secret may override the value in Development. The text looks like a hand-written development phrase, but it is the value used wherever nothing overrides it.

Fix: remove it from appsettings, add a secret Aspire parameter like `fids-jwt-key`, rotate the key, and treat the old one as burned (it stays in git history). Fail startup when the key is missing or shorter than 32 bytes.

---

## High

### H1. The new FIDS auth is not functional end to end
- `Fids/Aero.Fids.Web/Program.cs:40-48, 61-71, 128-138, 145`

1. `/api/fids-auth/login`, `/refresh` and `/logout` are anonymous. The tenant is resolved only from the signed-in user's claim, `LoginRequest` carries no tenant, so resolving `IDataStoreContext` calls `FindAsync("")` and throws "No 'FIDS.ConnectionString' configured for tenant ''". Result: 500 on every call.
2. Only cookie authentication is registered. There is no `AddJwtBearer`, so the issued JWT is accepted nowhere, including `/change-password`.
3. No `SignInAsync` exists in Fids. `Pages/Login.razor:31` posts to `/login`, which no endpoint handles, so the cookie is never created and the `[Authorize]` pages are unreachable.

Fix: decide on cookie or bearer. Map the auth group under a tenant route (as Flight does) or add a tenant field resolved before the DbContext, and add the cookie sign-in endpoint.

### H2. Nothing provisions the FIDS tenant database setting any more
- `Host/AppHost.cs:54-61, 89-95`; `Migrations/Aero.Fids.Migrations/Program.cs`; `Fids/Aero.Fids.Web/Program.cs:64-71`

The only writer of `InterfaceSettingKeys.FidsConnectionString` and the FIDS `TenantInterface` row is the legacy `Migrations/Program.cs:110-113`, which is no longer in the solution or the AppHost. The new Fids migration migrates one `fids` database and registers nothing in the catalog. On a fresh environment every FIDS data access throws. `fids-migrations` also waits on `tenantDb`, not on `tenantMigrations`.

Fix: move that provisioning into the new Fids (or tenant) migration project before deleting the legacy one.

### H3. FIDS-to-Flight service login endpoint no longer exists
- `Fids/Aero.Fids.Application/Flights/FlightBoardBootstrapper.cs:111` posts to `/{tenantId}/api/auth/client-token`
- `Shared/Aero.Shared.WebUtilities/EndPoints/AuthEndpoints.cs:22-54` maps no such route
- `Shared/Aero.Shared.Application/Handlers/Logins/ClientTokenCommandHandler.cs:19-22`

The call returns 404 and boards start empty. The handler is still registered by Flight but is also broken: it passes an empty `JwtOptions`, so `GenerateToken` would throw on the empty key and null `User`.

Fix: map the endpoint (anonymous, rate limited, with its validator) and build the token with key, issuer, audience, tenant and the `FidsService` role. `GenerateToken` currently requires a `User`, so add a service-principal overload.

### H4. AppHost resource names do not match service discovery names
- `Flight/Aero.Flight.Web/Program.cs:52-87` and `Fids/Aero.Fids.Web/Program.cs:101` use `https+http://api`
- `Host/AppHost.cs:77` names the resource `flight-api`; `fids-service` (89-95) has no `WithReference(flightApi)`

Neither front end can resolve the API under this AppHost, so Flight.Web login fails.

Fix: use `https+http://flight-api` (or name the resource `api`) and add the reference to `fids-service`.

### H5. Login has no brute-force protection
- `Shared/.../EndPoints/AuthEndpoints.cs:26-38`, `Handlers/Logins/LoginCommandHandler.cs:17-22`, `Validators/Users/CreateUserCommandValidator.cs:11`

No rate limiter, lockout or failed-attempt counter in either host, and the minimum password length is 6. An attacker can guess the well-known `admin` account without limit. The missing-user path also skips PBKDF2, so timing reveals which usernames exist. The Gateway defines an `api` limiter that no route uses.

Fix: ASP.NET Core rate limiting on login and refresh (partitioned by IP and by tenant+username), temporary lockout, a dummy hash verification for unknown users, longer minimum length.

### H6. Password change and admin reset leave sessions alive; new password is not validated
- `Shared/.../EndPoints/AuthEndpoints.cs:36, 43, 95-99`; `Fids/Aero.Fids.Application/Users/FidsUserService.cs:48-67`

- Neither path revokes refresh tokens. A stolen token keeps working after the victim changes the password, and each rotation extends it by another 7 days.
- `EndPointValidationFilter<LoginRequest / RefreshRequest / ChangePasswordRequest>` is a no-op: `AddUserManagement` registers validators for commands only (the request validators exist only in Scanner), and the filter passes through when none is found. `/change-password` accepts an empty new password; a missing one gives a 500.

Fix: revoke all refresh tokens on password change, reset and deactivation. Add validators for the three request types and make the filter fail when a validator is missing.

### H7. `PUT /api/roles/{name}/permissions` deletes every permission and adds none
- `Shared/Aero.Shared.Application/Handlers/RolePermissions/SetRolePermissionsCommandHandler.cs:17-25`

The insert loop is commented out. Saving a role's permissions wipes them, including `FidsService`.

Fix: restore the insert, validating against the `Permission` table so Flight and FIDS codes both work.

---

## Medium

### M1. Refresh token rotation has no reuse detection and can be raced
- `Handlers/Logins/RefreshTokenCommandHandler.cs:17-25`; migrations: `TokenHash` has no index (`Aero.Fids.Migrations/.../InitialCreate.cs:193`, `Aero.Flight.Migrations/.../InitialCreate.cs:1604`)

Two concurrent requests with one token both pass `IsActive` and both get a new pair. Replaying a revoked token is just a 401; the thief's descendant token survives. The anonymous lookup also scans an unindexed, never-purged table.

Fix: revoke with `ExecuteUpdateAsync(... WHERE TokenHash = h AND RevokedAt IS NULL AND ExpiresAt > now)` and require 1 affected row; on presentation of a revoked token revoke the user's whole family; unique index on `TokenHash`; purge job; absolute session lifetime.

### M2. Account expiry fields are never enforced
- `Handlers/Logins/LoginCommandHandler.cs:19-22`, `RefreshTokenCommandHandler.cs:21`

`User.ExpirationDate` and `PasswordExpirationDate` are stored but ignored, so an expired contractor account still logs in and refreshes. `MultipleLoginsAllowed` is ignored too (every login revokes all other sessions).

Fix: one `User.CanSignIn(now)` used by login and refresh.

### M3. Lower-casing the username at login locks out mixed-case FIDS users
- `Handlers/Logins/LoginCommandHandler.cs:16` (new in this change); `CreateUserCommandHandler.cs:15-18`; `FidsUserService.cs:25-31`

Creation stores the name as typed. Flight's column is `citext`, but FIDS uses `varchar` (`Aero.Fids.Migrations/.../InitialCreate.cs`, `FidsDbContext.cs:26-27`). A FIDS user created as `JSmith` can never log in, and `Admin` and `admin` can coexist.

Fix: make the FIDS column `citext` (preferred) or normalize on every write.

### M4. Audit support is missing or broken for FIDS and for roles
- `UserManagementServiceCollectionExtensions.cs:39`; `FidsDbContext.cs:20-110`; `Handlers/Audits/AuditQueryHandler.cs:16`

- FIDS maps no `UserAudit` entity and registers no `AuditInterceptor`: no audit rows are written, `CreatedBy`/`CreatedAt` on users stay empty, and `GET /api/users/{id}/audits` will throw (entity type not in the model).
- `AuditQueryHandler` does `int.Parse(query.Id)`. Role keys are strings, so Flight `GET /api/roles/{name}/audit` throws `FormatException`.

Fix: register the interceptor and map audit entities in FIDS; build the key JSON according to the key type.

### M5. Audit interceptor is not atomic, and `UserRole` loses the actor
- `Interceptors/AuditInterceptor.cs:72-98`; `Persistence/DataStoreContext.cs:27-52`

- Audit rows go in a second `SaveChanges` after the business data has committed. If it fails (connection drop, shutdown), the change stays without audit and the caller gets an error, inviting a duplicate retry.
- Only `SavedChangesAsync` is overridden: a synchronous `SaveChanges` captures changes and never writes them.
- `UserRole` is `IAuditable`, not `AuditBase`, so the interceptor does not stamp it; the context writes `CreatedBy = "SYSTEM"`, and on modification keeps the old `UpdatedBy`. Who granted a role is not on the row.

Fix: wrap both saves in one transaction (or add audit rows before the first save), handle or forbid the sync path, and resolve the current user for `IAuditable` too.

### M6. Two options and middleware defects in shared web code
- `Domain/SlowRequestOptions.cs:8-9` with `Middlewares/SlowRequestMiddleware.cs:24`: `Threshold` is get-only and never derived from `ThresholdMs`, so it is always zero. Every request in TextMessageParser and Scanner logs a warning plus all of its SQL.
- `Middlewares/ExceptionHandlingMiddleware.cs:49`: returns `ex.Message` to the client in all environments, which can expose database host, table and constraint names.

Fix: `Threshold => TimeSpan.FromMilliseconds(ThresholdMs)` with a validated default; generic detail outside Development.

### M7. JWT configuration is unvalidated and partly ignored
- `AuthServiceCollectionExtensions.cs:19`, `Services/JwtTokenService.cs:12,17`, `Handlers/Logins/LoginSession.cs:19-38`, `Flight.Api/Program.cs:45-62`

- No `ValidateOnStart`. With a missing or short key in FIDS, startup succeeds and login fails at signing time, after `LoginCommandHandler.cs:26-28` has already revoked the user's tokens.
- `Jwt:ExpiryMinutes` (480 in appsettings) is ignored; tokens last 15 minutes. Flight.Web stores no refresh token and signs the user out when the access token expires (`Flight.Web/Program.cs:36-47`), so sessions last 15 minutes.
- `JwtOptions` mixes configuration with per-call data (`User`, `TenantId`).
- Every host repeats its own `AddJwtBearer`; `AddSharedAuth` maps protected endpoints without it, which is how H1 happened. Flight keeps the default 5 minute `ClockSkew`.

Fix: `AddOptions<JwtOptions>().BindConfiguration("Jwt").Validate(...).ValidateOnStart()`, pass user and tenant as method arguments, and let `AddSharedAuth` configure bearer validation from the same options.

### M8. Flight migration run overwrites tenant records every time
- `Migrations/Aero.Flight.Migrations/Program.cs:62-63`; `Tenancy/TenantProvisioner.cs:21-24`

`ayt` and `saw` are hard-coded and upserted with `isActive: true`. A tenant an operator deactivated is silently reactivated on the next run, and a customised connection string is replaced. Both tenant databases also use the root server credentials (`ForTenant` only changes the database name), so database-level tenant isolation does not exist.

Fix: insert only when missing; take the tenant list from configuration; per-tenant database roles outside development.

### M9. Standard resilience handler retries unsafe methods
- `ServiceDefaults/Extensions.cs:28-35`

`AddStandardResilienceHandler()` with defaults retries POST, PUT and DELETE. A slow create-flight call from Flight.Web can be executed twice.

Fix: `options.Retry.DisableForUnsafeHttpMethods()`.

---

## Low

- **L1 PBKDF2** (`Services/PasswordHasherService.cs:9, 16`): 100,000 SHA-256 iterations (current OWASP guidance is 600,000) and the stored format has no iteration count or version, so it cannot be raised without breaking existing hashes. Add a version/iteration prefix and rehash on login.
- **L2 Sensitive logging by build flavour** (`Flight/Aero.Flight.Application/DependencyInjectionService.cs:92-95`, `Fids/.../IFidsDbContextFactory.cs:16-18`, `TextMessageParser/.../Program.cs:42-45`): `#if DEBUG` enables `EnableSensitiveDataLogging`; a Debug build deployed anywhere logs password hashes and token hashes. Gate on `IHostEnvironment.IsDevelopment()`.
- **L3 CORS** (`Fids.Web/Program.cs:73-75, 123`): any origin, method and header, applied globally including the auth endpoints. No credentials are allowed, so cookies are not exposed. Apply it only to the public board endpoints and hub.
- **L4 Tenant handling**: anonymous callers can enumerate tenants (`TenantResolutionMiddleware.cs:14-18`, 404 versus 401). FIDS does not check `IsActive` (`Fids.Web/Program.cs:133-135`), so a deactivated tenant's users keep access. The Flight tenant filter runs only for authenticated requests, and there is no fallback policy, so a new endpoint without `RequireAuthorization` is public.
- **L5 Stale migrations assembly name** `"AeroFlight.Migrations"` (`TenantCatalogServiceCollectionExtensions.cs:24`, `IFidsDbContextFactory.cs:15`, `AeroFlightDbContextFactory.cs:13`): no such assembly. Harmless until something calls `Migrate` through these, then it fails. Remove it from runtime contexts.
- **L6 DI**: sync-over-async `.GetAwaiter().GetResult()` inside a scoped factory (`Fids.Web/Program.cs:67-68`); Flight registers the auth services twice (`AddInfrastructure` then `AddSharedAuth`, harmless because of `TryAdd`); `AddUserManagement` uses `Add`, not `TryAdd`.
- **L7 Dead code**: shared `EndPoints/AuditEndpoints.cs` is mapped by no host and would expose any audit table to the `AnyRole` policy, which shared code never registers. Delete it, or require a permission before use. `ClientTokenCommandValidator` is unused until H3 is fixed.
- **L8 Gateway** (outside the assigned folders; startup effect unconfirmed): `Gateway/appsettings.json` routes reference policies `ScannerPolicy` and `SharedPolicy`, but `Gateway/Program.cs:72-104` registers only `ScannerJwt`, `FlightJwt`, `FidsJwt`; YARP is expected to reject the configuration. Default issuers (`flight-issuer`) do not match the Flight API (`AeroFlight`). It logs full query strings (`Program.cs:142-147`) and is not in the AppHost.
- **L9 Committed value outside scope**: `Scanner/Aero.Scanner.Mobile/appsettings.json:4` has a committed `ExitPassword`.
- **L10 Aspire**: `flight-api` does not `WaitFor(rabbitmq)`; no `WithHttpHealthCheck` on any project; `flight-api` references `flightDb` although the connection comes from the tenant catalog. ServiceDefaults has no Npgsql/EF tracing. Health endpoints being Development-only is correct.

---

## Leftovers

- **`Aero.Host/`** is leftover: the stock "Aspire AKS starter" template (weather API, Blazor sample, Azure Redis/AKS, net10.0). It is untracked, not in `Aero.slnx`, and nothing references it. It pins package versions inline although the repository uses central package management. Delete it before it is committed by accident; the real AppHost is `Host/`.
- **`Migrations/Aero.Migrations.csproj`** with `Migrations/Program.cs`, `Seeders/`, `Interceptors/`, `Options/`, the old `Migrations/{Airport,Fids,Tenant}` folders and the root design-time factories is the legacy project: not in `Aero.slnx`, net10.0, no project references, `Seeds/*.csv` already deleted, and its default globbing would pull in the new sibling projects' sources. Remove it after moving the FIDS provisioning (H2). Check whether anything else it seeded (demo display clients are copied but not registered in the new `Program.cs`) is still wanted.
- Migrations were squashed into new `InitialCreate` files. Unconfirmed: existing development databases on the persistent `aeroflight-postgres-data` volume will likely need to be dropped.

## Checked and found sound
AES-GCM usage with a random nonce and 32-byte key check; salted PBKDF2 with fixed-time comparison (the swapped `Verify` arguments are now consistent at all callers read); 64-byte random refresh tokens stored hashed; Flight bearer validation checks issuer, audience, lifetime and signature; the new `tenant` claim matches the Flight tenant filter; config cache keys include the tenant; AppHost secrets are secret parameters; password hash is excluded from Flight audit snapshots.

## Not reviewed
TextMessageParser and Scanner authorization, migration SQL line by line, seed CSV data, and Fids anonymous board/signage/hub endpoints beyond noting that they trust a `tenant` query parameter by design.
