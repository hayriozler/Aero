# Status re-check: Shared, Aspire, tenancy and security (2026-12-03, fourth run)

> Historical: written on 2026-12-03, before Scanner.Api was split into Application and Infrastructure projects (commit 8953152). Paths, line numbers and the startup seeding it describes for Scanner may be out of date.

This run re-checks every finding of the previous status report (2026-12-03, against `c68ec97`): the old 2026-11-30 findings and N1-N16. It was a static read of the working tree at HEAD `c189252` plus the uncommitted and untracked changes (`git status --short`, including the new `src/TextMessageParser/Aero.TextMessageParser.Api/Auth/` and `src/Fids/Aero.Fids.Application/Flights/FlightApiClientSettings.cs`). I read `git diff c68ec97 -- src/Shared src/Aspire src/Tenancy`, the current code in those folders, and the host code that uses them (Flight.Api, Fids.Web, Scanner.Api, TextMessageParser.Api, Gateway, the migration projects). Nothing was built, run or tested, so anything that depends on runtime behaviour is marked [unconfirmed]. Paths are relative to the repository root.

The owner has decided these points, so they are listed as by design and not as problems: the shared audit endpoint is open to Scanner roles (N1); the old Flight JWT key in git history will not be rotated for now (C2); secrets for external client apps are generated and inserted by hand as PBKDF2 hashes. The earlier decision that the TextMessageParser endpoints are anonymous no longer applies: they now require a client token (`src/TextMessageParser/Aero.TextMessageParser.Api/Tenancy/ITenantEndpoints.cs:15`).

## Summary

- Old findings (46): FIXED 10 (C1, C2, H1, H2, H3, H4, H7, L7, L8, Aero.Host/legacy Migrations). CHANGED 7 (H6, M1, M7, L2, L5, L6, L10). STILL OPEN 28 (H5, M2, M3, M4, M5, M6, M8, M9, L1, L3, L4, L9, N1 (accepted by the owner), N2-N16). CANNOT TELL 1 (squashed migrations on the old volume).
- NEW: 6 (N17-N22).
- The client-secret change is sound in itself. `ClientAppManager` checks the begin and end dates and verifies a PBKDF2 hash (`src/Shared/Aero.Shared.Infrastructure/Tenancy/ClientAppManager.cs:12-24`), `GetSecretAsync` is gone (`src/Shared/Aero.Shared.Application/Managers/IClientAppManager.cs:3-8`), and the seeder stores only the hash and logs only the client id and tenant id (`src/Tenancy/Aero.Tenant.Migrations/Seeder/ClientAppSeeder.cs:16-38`). The hasher and the manager are both scoped (`TenantCatalogServiceCollectionExtensions.cs:36-37`).
- Tenant isolation still holds wherever tokens are used. Flight compares the route tenant with the token claim (`src/Flight/Aero.Flight.Api/Infrastructure/TenantAuthorizationExtensions.cs:14-24`). Fids and Scanner read the tenant from the signed claim (`src/Fids/Aero.Fids.Web/Program.cs:152`, `src/Scanner/Aero.Scanner.Api/Tenancy/ScannerTenantMiddleware.cs:14`). TextMessageParser now does the same and returns 403 when the `X-Tenant-Id` header names a different tenant (`TenantHeaderMiddleware.cs:38-47`). I found no path that lets a token for tenant A act on tenant B. The new gap is between services, not between tenants: a client app is not tied to a service (N17).
- Top 3 to do:
  1. Throttle the anonymous login and client-token endpoints (H5, N18). The only rate limiter is the gateway's 300 requests/minute/IP, and the services can be reached directly. Each client-token call now runs PBKDF2. Flight and TextMessageParser expose it, and so do the three login endpoints.
  2. Bind each client app to the service it is meant for, and require a scope or role on the TextMessageParser endpoints (N17). Today the `Aero.Fids` secret, which is seeded for every tenant, also gets a TextMessageParser token that can read and acknowledge parsed messages.
  3. Give `scanner-api` its own `Jwt__Key` parameter (N3). Flight, Fids and now TextMessageParser each get a key from the AppHost (`AppHost.cs:55,76,98`), but Scanner still signs with the development key committed to git (`AppHost.cs:111-116`). Anyone with the repository can mint a Scanner Admin token for any tenant.

---

## Critical

| ID | Status | Category | Evidence |
|---|---|---|---|
| C1 Identity endpoints without permission | FIXED | Security | No change. Each identity endpoint has its own permission policy. The groups use only `RequireAuthorization()` (`src/Flight/Aero.Flight.Api/Endpoints/Identities/UserEndpoints.cs:19`, `RoleEndpoints.cs:25`, the same in Fids), so a new endpoint added without a policy would still only need a signed-in user. |
| C2 Flight JWT key committed / not passed | FIXED | Security | `src/Aspire/Aero.AppHost/AppHost.cs:13,76` passes the `flight-jwt-key` parameter as `Jwt__Key`, and `src/Flight/Aero.Flight.Api/appsettings.json:14-18` contains no key. The old key stays in git history (owner decision). |

## High

| ID | Status | Category | Evidence |
|---|---|---|---|
| H1 FIDS auth not functional | FIXED | Bug | Cookie, bearer and `X-Tenant-Id` paths are present (`src/Fids/Aero.Fids.Web/Program.cs:43-70,149-167`). Runtime behaviour is [unconfirmed]. |
| H2 FIDS tenant DB setting not provisioned | FIXED | Bug | `src/Tenancy/Aero.Tenant.Migrations/Program.cs:82-85` writes `FIDS.ConnectionString` for each tenant. `fids-migrations` waits for the tenant and flight migrations (`AppHost.cs:89-90`). |
| H3 client-token endpoint missing | FIXED | Bug | Mapped at `src/Flight/Aero.Flight.Api/Program.cs:91` and registered at `src/Flight/Aero.Flight.Application/DependencyInjectionService.cs:78`. FIDS now reads its secret from configuration (`Fids.Web/Program.cs:119`, `FlightBoardBootstrapper.cs:152-160`), because the catalog keeps only the hash. |
| H4 Service discovery names | FIXED | Bug | `Fids.Web/Program.cs:117` uses `https+http://flight-api`, and `fids-service` references `flightApi` (`AppHost.cs:96`). |
| H5 No login brute-force protection | STILL OPEN | Security | The only `AddRateLimiter` in `src` is in the gateway (`src/Gateway/Aero.Gateway/Program.cs:13-27`). `LoginCommandHandler.cs:18-23` skips PBKDF2 for unknown or inactive users, so response timing still shows which usernames exist. There is no lockout. The FIDS cookie `POST /login` is unthrottled (`CookieAuthEndpoints.cs:18`). The new client-token endpoints have the same problem (N18). |
| H6 Sessions survive password change; requests not validated | CHANGED | Security | No change since the last run. Change-password revokes refresh tokens in the same save (`src/Shared/Aero.Shared.WebUtilities/EndPoints/AuthEndpoints.cs:125-126`). The validation filter still lets a request through when no validator is registered and only logs a warning once (`src/Shared/Aero.Shared.WebUtilities/Validations/EndPointValidationFilter.cs:15-21`). Access tokens are not revoked (N15). |
| H7 Role-permission save | FIXED | Bug | No change (`SetRolePermissionsCommandHandler.cs`, style edits only). |

## Medium

| ID | Status | Category | Evidence |
|---|---|---|---|
| M1 Refresh rotation | CHANGED | Security | No change. The race is fixed (`RefreshTokenCommandHandler.cs:25-29`). There is still no reuse detection and no purge, and the conditional update does not check `ExpiresAt`. Flight and FIDS have no `TokenHash` index (`AeroFlightDbContextModelSnapshot.cs:3729`, `FidsDbContextModelSnapshot.cs:282`); Scanner does (`IdentityConfigurations.cs:105`). |
| M2 Account expiry not enforced | STILL OPEN | Security | `LoginCommandHandler.cs:20` checks only `IsActive`. `src/Shared/Aero.Shared.Domain/Identity/User.cs:10-12` (`PasswordExpirationDate`, `MultipleLoginsAllowed`, `ExpirationDate`) are still ignored. Every login revokes the user's other sessions (`LoginCommandHandler.cs:27`). |
| M3 Lower-cased login vs FIDS varchar | STILL OPEN | Bug | `LoginCommandHandler.cs:17` lower-cases the name and compares with `ToLower()` at line 20. The FIDS column is plain varchar with a case-sensitive unique index (`src/Fids/Aero.Fids.Infrastructure/Persistence/FidsDbContext.cs:27-28`). `FidsUserService.cs:25,31` checks for duplicates and stores the name exactly as typed, so `Admin` and `admin` can both exist, and login then picks one of them. |
| M4 Audit for FIDS and roles | STILL OPEN | Bug | Fids maps no `UserAudit` and registers no `AuditInterceptor`, but `Fids.Web/Endpoints/Identities/UserEndpoints.cs:107-110` queries it. `AuditQueryHandler.cs:16` calls `int.Parse`, while Flight passes a role name (`Flight.Api/Endpoints/Identities/RoleEndpoints.cs:115-118`). |
| M5 Audit interceptor not atomic | STILL OPEN | Bug | `src/Shared/Aero.Shared.Infrastructure/Interceptors/AuditInterceptor.cs:72-89` saves the audit rows in a second `SaveChangesAsync` after the commit, and the sync path has no `SavedChanges` override. `DataStoreContext.cs:39-46` falls back to `"SYSTEM"`. |
| M6 SlowRequest threshold / exception detail | STILL OPEN | Bug | `src/Shared/Aero.Shared.Domain/SlowRequestOptions.cs:9`: `Threshold` is get-only and always zero, so `SlowRequestMiddleware.cs:24` logs every request with all its SQL. `ExceptionHandlingMiddleware.cs:49` returns `ex.Message` in every environment; the TextMessageParser API uses it (`Program.cs:67`). |
| M7 JWT configuration | CHANGED | Best practice | `AddSharedAuth` validates the options at startup (`AuthServiceCollectionExtensions.cs:21-27`). `JwtOptions` still carries `User`, `TenantId` and `ExtraClaims` (`src/Shared/Aero.Shared.Domain/JwtOptions.cs:11-14`). There are now four separate `AddJwtBearer` setups: Flight (`Program.cs:48-64`), Fids (`Program.cs:57-70`, falls back to an empty key at line 68), Scanner (`InstallServices.cs:27-46`) and TextMessageParser, which also skips the shared validation (N19). |
| M8 Migrations overwrite tenant records; root credentials | STILL OPEN | Security | `src/Tenancy/Aero.Tenant.Migrations/Program.cs:53-57,92` upserts `AYT` and `SAW` with `isActive: true` on every run. `TenantProvisioner.cs:29,47` reactivates the tenant and overwrites every setting. Every connection string is the catalog connection string with only the database name changed (`Program.cs:69`), so every service uses the Postgres superuser. |
| M9 Resilience retries unsafe methods | STILL OPEN | Bug | `src/Aspire/Aero.ServiceDefaults/Extensions.cs:32` calls `AddStandardResilienceHandler()` without `DisableForUnsafeHttpMethods()`. |

## Low

| ID | Status | Category | Evidence |
|---|---|---|---|
| L1 PBKDF2 | STILL OPEN | Security | `src/Shared/Aero.Shared.Infrastructure/Services/PasswordHasherService.cs:10` uses 100,000 iterations, and the stored format `salt.hash` has no version (`:17`). Client-app secrets now use the same format, so a future change of parameters will have to handle both kinds of hash. |
| L2 Sensitive logging | CHANGED | Security | No change. Sensitive data logging is behind `#if DEBUG` everywhere: `Scanner.Api/Program.cs:49-52`, `TextMessageParser.Infrastructure/DependencyInjection.cs:32-34`, `Flight.Infrastructure/DependencyInjection.cs:42-44`, `FidsDbContextFactory.cs:12-13`. It depends on the build configuration, not on `IsDevelopment()`. |
| L3 CORS | STILL OPEN | Security | `Fids.Web/Program.cs:89-90` allows any origin, and the policy is applied globally at line 144, including to the auth and admin endpoints. Credentials are not allowed. |
| L4 Tenant handling | STILL OPEN | Security | Fids still does not check `IsActive` in its tenant middleware (`Fids.Web/Program.cs:157-158`) or in the cookie login (`CookieAuthEndpoints.cs:38-40`). Scanner (`ScannerTenantMiddleware.cs:21`), TextMessageParser (`TenantHeaderMiddleware.cs:67`) and Flight (`TenantResolutionMiddleware.cs:14`) do. Flight returns 404 for an unknown tenant before authentication (`TenantResolutionMiddleware.cs:13-19`), so tenant names can be enumerated. No host sets a `FallbackPolicy`. |
| L5 Stale migrations assembly name | CHANGED | Maintainability | No change. `"AeroFlight.Migrations"` remains in `Fids.Infrastructure/Persistence/FidsDbContextFactory.cs:11` and `Flight.Infrastructure/Persistence/AeroFlightDbContextFactory.cs:14`. |
| L6 DI | CHANGED | Maintainability | `AddUserManagement` still uses `Add`, not `TryAdd` (`UserManagementServiceCollectionExtensions.cs:29-40`). `ITenantContext` is registered by `AddTenant` (`TenantCatalogServiceCollectionExtensions.cs:38`) and again by Fids (`Program.cs:80`), Scanner (`Program.cs:64`) and Flight (`Flight.Infrastructure/DependencyInjection.cs:30`). This is harmless while the types are the same. The new `IPasswordHasherService` registration uses `TryAddScoped` in both places (`:36` and `AuthServiceCollectionExtensions.cs:70`), which is correct. |
| L7 Dead code | FIXED | Maintainability | No change. |
| L8 Gateway | FIXED | Bug | The new `textParserAuthRoute` uses the `api` limiter like every other route (`src/Gateway/Aero.Gateway/appsettings.json:24-29`). |
| L9 Committed value | STILL OPEN | Security | `src/Scanner/Aero.Scanner.Mobile/appsettings.json:4` (`ExitPassword`). |
| L10 Aspire | CHANGED | Best practice | New: ServiceDefaults adds Npgsql metrics and tracing (`Extensions.cs:61,76`). Still open: `flight-api` references RabbitMQ but does not `WaitFor` it (`AppHost.cs:74`); no project has `WithHttpHealthCheck`; there are no database or RabbitMQ health checks (`Extensions.cs:103-110`); the TextMessageParser API never calls `MapDefaultEndpoints` (`TextMessageParser.Api/Program.cs:65-83`), so it has no `/health` or `/alive` endpoint. |

## Leftovers

| ID | Status | Category | Evidence |
|---|---|---|---|
| Aero.Host and legacy Migrations | FIXED | Maintainability | No change. |
| Squashed migrations on the old volume | CANNOT TELL | Bug | No change: one `20261203093234_InitialCreate` (`src/Tenancy/Aero.Tenant.Migrations/Migrations/`). On an existing `aeroflight-postgres-data` volume it will probably fail with "relation already exists" [unconfirmed]. |

## Previous NEW items

| ID | Status | Category | Evidence |
|---|---|---|---|
| N1 Shared audit endpoint open to Scanner roles | STILL OPEN (accepted by owner) | Security | `AuditEndpoints.cs:28` uses `Policies.AnyRole`, mapped at `Scanner.Api/Program.cs:118`. The query runs on the caller's own tenant database. |
| N2 No deny-list for extra claims | STILL OPEN | Security | `JwtTokenService.cs:29-33` adds `ExtraClaims` without checks. Three callers use it now: `LoginSession.cs:28-31`, `ClientTokenCommandHandler.cs:40` and TextMessageParser's `ClientTokenHandler.cs:43`. A provider could add a second `tenant` or `role` claim. |
| N3 Scanner committed dev key and seed password | STILL OPEN | Security | `src/Scanner/Aero.Scanner.Api/appsettings.Development.json:9,12`. `scanner-api` gets only the encryption key (`AppHost.cs:111-116`), so under the AppHost it signs with the committed key. Every other token-issuing service now gets its own key parameter (`AppHost.cs:55,76,98`). |
| N4 Scanner own `AddJwtBearer` | STILL OPEN | Best practice | `Scanner.Api/Extensions/InstallServices.cs:27-46` reads `Jwt:Key` directly. See M7. |
| N5 Cookie forwards to JWT on any bearer header | STILL OPEN | Security | `Fids.Web/Program.cs:52-55`. |
| N6 FIDS cookie lives 8h without revalidation | STILL OPEN | Security | `Fids.Web/Program.cs:50`. There is no `OnValidatePrincipal`. |
| N7 FIDS `X-Tenant-Id` gives 500 for unknown tenants | STILL OPEN | Bug | `Fids.Web/Program.cs:152-166`: an unknown tenant skips resolution and the request goes on without one. `FidsTenantResolver.cs:15` leaves the connection string null when the tenant has no FIDS interface. |
| N8 Every service decrypts every tenant's connection strings | STILL OPEN | Security | `TenantStore.cs:41-66` decrypts every setting of every tenant and caches the result (`:17,80-81`). All nine projects get the same `Tenancy__EncryptionKey` (`AppHost.cs:34,44,54,67,75,88,97,107,115`). The TextMessageParser API now requires a token, which lowers its exposure, but it still holds the Flight, FIDS and Scanner superuser connection strings. `TenantInterfaceSettingInfo` is still a positional record that prints `Value` (`TenantInterfaceSettingInfo.cs:3`). Nothing logs it today; the only log in `TenantStore` writes the tenant id (`:76`). |
| N9 `TenantContext.GetSettingValueAsync` replaces the pinned tenant | STILL OPEN | Bug | `src/Shared/Aero.Shared.Application/Tenancy/TenantContext.cs:13-21`. Used by `FidsTenantResolver.cs:15` and `ScannerTenantResolver.cs:14`. |
| N10 Wrong encryption key hides every tenant | STILL OPEN | Best practice | Only the key length is checked (`TenantCatalogServiceCollectionExtensions.cs:18-20`). Decrypt failures are logged and the tenant is skipped (`TenantStore.cs:74-77`). |
| N11 TextMessageParser migrations do not wait for completion | STILL OPEN | Bug | `AppHost.cs:48` uses `.WaitFor(tenantMigrations)`; the other migration projects use `WaitForCompletion` (`:68,89,109`). |
| N12 Loose ends in the tenant migrations project | STILL OPEN | Maintainability | `Program.cs:31` still resolves the scoped `TenantDbContext` from the root provider. The new seeder correctly uses a scope (`:51-52`). The history table differs between design time (`TenantDbContextOptionsFactory.cs:10`) and runtime (`TenantCatalogServiceCollectionExtensions.cs:26-31`). `UseTenantNpgsql` is unused (`TenantMigrationsConfiguration.cs:11-13`). The project references `Aero.Shared.WebUtilities` only for `AddTenant` (`Aero.Tenant.Migrations.csproj:24`). |
| N13 `TenantInterfaceSettingConst` declares the Domain namespace | STILL OPEN | Maintainability | `src/Shared/Aero.Shared.Contracts/Tenancy/TenantInterfaceSettingConst.cs:1`. |
| N14 Password and request validation rules differ | STILL OPEN | Security | Change-password requires at least 8 characters (`LoginRequestValidator.cs:25`). Create needs 6 (`CreateUserCommandValidator.cs:11`), and so do Fids create and reset (`FidsUserService.cs:22,51`). Scanner registers its own weaker validators after the shared ones (`Scanner.Api/Program.cs:69,74`; `Validators/AuthValidators.cs:6-27`). |
| N15 Access tokens outlive revocation by up to 8 hours | STILL OPEN | Security | Flight tokens last 480 minutes (`Flight.Api/appsettings.json:17`). Fids sets no lifetime and gets the 480-minute default (`JwtOptions.cs:10`, `Fids.Web/appsettings.json:14-17`). This now applies to client tokens too: setting `EndDateTime` on a client app does not invalidate a Flight client token that was already issued. |
| N16 Cancellation not passed | STILL OPEN | Best practice | `PermissionAuthorizationHandler.cs:16` passes `CancellationToken.None`. `ScannerTenantResolver.ResolveAsync` takes no token (`ScannerTenantResolver.cs:11`). |

---

## New findings

### N17. Client apps are not tied to a service; TextMessageParser accepts any client app of the tenant
- Severity: Medium. Category: Security.
- Evidence: A `ClientApp` row has only a name, tenant, secret and validity dates (`src/Shared/Aero.Shared.Domain/ClientApp.cs:3-9`), keyed on `Name` + `TenantId` (`src/Shared/Aero.Shared.Infrastructure/Persistence/TenantDbContext.cs:28-29`). Flight's `ClientTokenCommandHandler.cs:22` and TextMessageParser's `Auth/ClientTokenHandler.cs:27` both call the same `VerifyAsync`, so a secret that works for one service works for the other. The TextMessageParser endpoints only require a signed-in caller (`ITenantEndpoints.cs:15`), with no role or `client_id` check. As a result, the `Aero.Fids` secret, which is seeded for every tenant (`Tenant.Migrations/Program.cs:53-61`), can get a TextMessageParser token. With it, a caller can post text messages and read and acknowledge parsed messages (`ParsedMessageEndpoints.cs:18,41`, `TextMessageEndpoints.cs:16`). Acknowledging removes the messages from every other consumer's unconsumed list. The reverse also works: a secret given to an external TextMessageParser consumer gets a Flight token. That token has no role, so permission policies refuse it, but it passes every endpoint that needs only authentication. A smaller point: `ClientAppRoles` matches ids ignoring case (`ClientAppRoles.cs:14`), while the database lookup is case-sensitive, so a row inserted by hand as `aero.fids` would get the `FidsService` role.
- Fix: add a service (audience) column to `ClientApp` and pass the expected value to `VerifyAsync`. In TextMessageParser, require a policy that checks `client_id` or a scope claim. Make `ClientAppRoles` case-sensitive.

### N18. Client-token endpoints: unthrottled PBKDF2, client id enumeration, per-failure logs
- Severity: Low. Category: Security.
- Evidence: Each call to `/{tenant}/api/auth/client-token` (Flight) and `/api/textparser-auth/client-token` (TextMessageParser) runs one PBKDF2 with 100,000 iterations (`ClientAppManager.cs:24`, `PasswordHasherService.cs:10`), and neither service has a rate limiter (see H5). An unknown client id, or an app outside its validity window, returns before the hash is computed (`ClientAppManager.cs:17-22`), so response timing shows which client ids exist for a tenant. TextMessageParser logs a warning with the caller-supplied client id on every failure (`ClientTokenHandler.cs:29`). This lets anyone fill the logs with chosen text. `ClientTokenCommandValidator.cs:10-11` sets no maximum lengths.
- Fix: add a per-IP fixed-window limiter on the client-token and login endpoints in each service. Run a dummy `Verify` when the app is not found. Add maximum lengths in the validator (the id column is 35 characters, `TenantDbContext.cs:30`).

### N19. TextMessageParser JWT setup skips the shared option checks
- Severity: Low. Category: Best practice.
- Evidence: `src/TextMessageParser/Aero.TextMessageParser.Api/Program.cs:36-54` binds `JwtOptions` with plain `Configure` and builds its own bearer validation. It does not use `AddSharedAuth`'s rules: a key of at least 32 bytes, a required issuer and audience, `ExpiryMinutes` between 1 and 1440, and `ValidateOnStart` (`AuthServiceCollectionExtensions.cs:21-27`). The service starts with a short `textparser-jwt-key` and fails only on the first token request, as a 500 whose body includes the exception message (`ExceptionHandlingMiddleware.cs:49`) [unconfirmed]. This is the fourth separate bearer setup (M7).
- Fix: move the `AddOptions<JwtOptions>()...ValidateOnStart()` part of `AddSharedAuth` into its own method, call it here, and build `TokenValidationParameters` from the validated options in one shared helper.

### N20. Postgres slow-statement logging writes parameter values to the container log
- Severity: Info. Category: Security.
- Evidence: `AppHost.cs:21-23` sets `log_min_duration_statement=200`, and the comment there says the statement is logged "with its duration and parameters". By default Postgres logs bind parameters at full length [unconfirmed]. For a slow statement, the log then contains usernames (`LoginCommandHandler.cs:20`), refresh-token hashes (`RefreshTokenCommandHandler.cs:19`), client-app hashes when the seeder writes them, and business data. Tenant connection strings are encrypted before they reach SQL (`TenantProvisioner.cs:42`). The setting applies only to the local AppHost, so the risk is small.
- Fix: also pass `-c log_parameter_max_length=0`, or a small limit, if parameter values are not needed.

### N21. `FlightApiClientSettings` is a record that prints the client secret
- Severity: Low. Category: Security.
- Evidence: `src/Fids/Aero.Fids.Application/Flights/FlightApiClientSettings.cs:5` is a positional record. Its generated `ToString()`, and any serializer or log destructuring, output `ClientSecret` in plain text. It is a singleton (`Fids.Web/Program.cs:119`) injected into `FlightBoardBootstrapper` (`FlightBoardBootstrapper.cs:20`). Nothing logs it today; the bootstrapper logs only the client id and tenant id (`:155,164-166`). This is the same pattern as `TenantInterfaceSettingInfo` (N8).
- Fix: make it a class with no `ToString` that shows the value (or override `ToString`), or bind `FlightApi` to an options class.

### N22. Leftovers from the client-app and style changes
- Severity: Info. Category: Maintainability.
- Evidence: `ClientAppIds.Flight`, `.Scanner` and `.TextMessageParser` (`src/Shared/Aero.Shared.Contracts/Tenancy/ClientAppIds.cs:6,7,9`) are not used anywhere; only `.Fids` is (grep of `ClientAppIds.`). According to `REVIEW-REPORT.md`, an earlier version of the seeder created rows for all four ids. On a volume created then, those rows remain, and their secrets are not in `salt.hash` form, so `Verify` always fails for them (`PasswordHasherService.cs:22-23`) [unconfirmed]. That is harmless but confusing. `src/Shared/Aero.Shared.Infrastructure/Aero.Shared.Infrastructure.csproj:14` adds `<None Include="Extensions\EntityTypeBuilderAuditExtensions.cs" />`, and `Scanner.Api.csproj` adds the same kind of item for `HttpContextClaimsExtensions.cs`. Both files are still compiled through the default glob, so these items look like accidental IDE edits.
- Fix: remove the unused ids or seed them on purpose. Delete stale `ClientApps` rows. Remove the `None` items.

## Checked and sound
- Client secrets: only PBKDF2 hashes are stored, verification uses fixed-time comparison (`PasswordHasherService.cs:29-30`), and the begin and end dates are checked (`ClientAppManager.cs:20-22`). The seeder re-hashes only when the configured secret no longer verifies (`ClientAppSeeder.cs:27-31`), and no code path logs a secret. The AppHost passes `fids-client-secret` only to the tenant migrations and to FIDS (`AppHost.cs:35,93`), and `textparser-jwt-key` only to the TextMessageParser API (`:55`).
- Lifetimes: `ClientAppManager`, `IPasswordHasherService` and `ClientAppSeeder` are scoped and depend only on singletons (`IDbContextFactory`, `TimeProvider`) or on each other. `TenantStore` and `TenantProvisioner` are singletons and use only the context factory. The TextMessageParser `JwtTokenService` singleton has no state (`JwtTokenService.cs:11-59`).
- Tracing: `AddNpgsql()` traces the tenant databases. The catalog context turns off command and batch spans (`TenantCatalogServiceCollectionExtensions.cs:29-31`), so catalog queries, which carry encrypted settings, do not reach OTLP. The exact span tags, and whether Npgsql records parameter values (off by default), are [unconfirmed].
- TextMessageParser tenant flow: authentication runs before the tenant middleware (`Program.cs:69-71`). An authenticated caller always gets the tenant from its token. The header is used only on anonymous endpoints, and the tenant must be active and have a text parser database (`TenantHeaderMiddleware.cs:38-80`).
