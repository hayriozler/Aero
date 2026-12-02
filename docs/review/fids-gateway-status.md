# Status re-check: FIDS, FIDS migrations, Gateway (old report 2026-11-30, re-checked 2026-12-02)

> Update, 2026-12-02 (evening): **C1 remainder FIXED** (`<persist-component-state />` is in `_Host.cshtml`). **H5, H6, M4, M5 and L4 are FIXED** with tests in `tests/Aero.Fids.Tests` (39 tests): the mapper keeps null placeholders so codes, statuses and display codes line up; rules are keyed by target and flight type; one filter (`FlightBoardStore.IsOnBoard`) serves the load and the live path and uses the tenant-local date; `Evict()` plus a one-minute sweeper remove stale and earlier-day flights and push removals to screens; the bootstrapper is a singleton that retries failed logins and loads and applies REST rows only when the entry is absent. **C3, H9 and M10 (Gateway) are FIXED** by making the gateway a router (routes, service-discovery destinations, rate limiter on all routes, no query string in logs); `tests/Aero.Gateway.Tests` has 12 tests. Risks the agent noted: the board window is now today and tomorrow in the tenant time zone; the list-screen push sends a whole-board snapshot and was not tried in a browser. Still open: M3 (queue loss, eager bootstrapper stopping the host), the rest of the Low items.

> Update, later on 2026-12-02: **H4 is now FIXED** and the board-load part of **H5** is unblocked. `Fids.Web` uses `https+http://flight-api`, `fids-service` references and waits for `flight-api` in the AppHost, `Flight.Api` maps `POST /{tenantId}/api/auth/client-token`, and `ClientTokenCommandHandler` now issues a valid token for the `FidsService` role (`flight.view`). Tests: `tests/Aero.Fids.Tests/ClientTokenTests.cs`. Not run end to end [unconfirmed]. Still open: `<persist-component-state />`, the mapper and board data bugs, the Gateway.

Method: static reading of the current tree only. Nothing was built or run. "[unconfirmed]" marks runtime claims I did not execute. Paths are under `D:\SourceCodes\Z&M\Aero`. `Web` = `src\Fids\Aero.Fids.Web`, `App` = `src\Fids\Aero.Fids.Application`, `Mig` = `src\Fids\Aero.Fids.Migrations`, `GW` = `src\Gateway\Aero.Gateway`.

## Summary

- Of 30 old findings: FIXED 3 (C2, H1, H7), CHANGED 7 (C1, H2, H3, H8, M2, M11, L7; partly fixed), STILL OPEN 20, CANNOT TELL 0.
- NEW: 6 (N1-N6).
- Top 3 still to do:
  1. Gateway is untouched since the old review (C3, H9, M10): fix the policy names, register the schemes once, add it to the AppHost, align paths and issuers.
  2. FIDS-to-Flight board load (H4, H5): `https+http://api` vs resource `flight-api`, no `WithReference(flightApi)`, and the `client-token` endpoint is still not mapped anywhere. Boards start empty. Also add `<persist-component-state />` to `_Host.cshtml` (C1 remainder), or the new login form posts an empty antiforgery token once the circuit is live [unconfirmed].
  3. Data-correctness bugs in the mapper and board (H6, L4, M4, M5): resource status index shift, per-target rules, no eviction, UTC "today".

## Critical

### C1. No login or logout handler -> CHANGED (handlers added, token persistence still missing)
- Fixed: `/login` and `/logout` are mapped, `Web\Endpoints\Identities\CookieAuthEndpoints.cs:35-36`, called from `Web\Program.cs:164`. Login resolves the tenant from the posted `TenantId` before the handler (`:55-58`), signs in with name, id, `tenant` and role claims (`:65-74`), and validates `ReturnUrl` as local (`:86-89`).
- Still open: `Web\Pages\_Host.cshtml` has no `<persist-component-state />` (grep found no `persist`). `Login.razor:78-95` still relies on `PersistentComponentState`. After the circuit takes over, `_antiforgeryToken` is null and the hidden field is empty, so the `[FromForm]` post would fail antiforgery validation. [unconfirmed]
- Fix: add the tag helper as the last element of `<body>` in `_Host.cshtml`.

### C2. Nothing provisions `FIDS.ConnectionString` or migrates the per-tenant DB -> FIXED
- `Mig\Program.cs:254-281` loops over active tenants, writes `FidsConnectionStrings.ForTenant(...)` (`{tenant}_fids`, `Infrastructure\Persistence\FidsConnectionStrings.cs:7-8`) into the interface setting (`:266`), migrates, then runs the identity, field-mapping and status-mapping seeders per tenant.
- AppHost: `fids-migrations` gets `tenantDb`, `Seed__AdminPassword`, `Tenancy__EncryptionKey`, waits for tenant and flight migrations (`src\Aspire\Aero.AppHost\AppHost.cs:82-89`); `fids-service` waits for it (`:90-96`). In `Aero.slnx:40`.
- Note: the migrations project depends on Flight migrations having created the tenants (`Mig\Program.cs:255-258`). The FIDS database itself is created by `MigrateAsync` [unconfirmed].

### C3. Gateway references policies that do not exist -> STILL OPEN
- `GW\appsettings.json:31,38,45,52,59,66` still use `ScannerPolicy` and `SharedPolicy`. `GW\Program.cs` defines only `ScannerJwt`, `FlightJwt`, `FidsJwt`.
- Scanner and Flight policies are still added only when the key is empty (`Program.cs:72,80`). The FidsJwt policy is still duplicated (`:88-103`). All keys are empty in `appsettings.json:12,18,24`, so no `AddAuthentication` runs, yet `UseAuthentication` is called (`:150`). Startup failure [unconfirmed].
- The Gateway diff since 683361f is 6 lines; none touch this.

## High

### H1. Sync-over-async in the DbContext factory -> FIXED
- `Web\FidsTenantResolver.cs:12-16` loads the connection string asynchronously. `Infrastructure\DependencyInjection.cs:15-21` only reads the already-loaded value and throws if null. No `GetAwaiter().GetResult()` remains in `Web\Program.cs`.

### H2. Tenant not guaranteed set before child pages resolve services -> CHANGED (still a race)
- `Web\Shared\MainLayout.razor:88-101` still resolves the tenant in `OnParametersSetAsync` and renders `@Body` (`:72`) at the first incomplete await. If `TenantStore.FindAsync` or the settings lookup is not cached, a page's `[Inject]` of a DbContext-dependent service gets "No FIDS connection string is set..." (`DependencyInjection.cs:18-19`). Now it fails with a clear message instead of a deadlock, but the race remains.
- Fix: a `CircuitHandler` that resolves the tenant on connection, or gate `@Body` on a resolved flag.

### H3. `/api/fids-auth` endpoints cannot work -> CHANGED (likely works now) [unconfirmed]
- Anonymous calls name the tenant in an `X-Tenant-Id` header (`Web\Program.cs:146-149`) and the tenant is resolved (`:150-155`). A `JwtBearer` scheme is added (`:59-72`) and the cookie scheme forwards `Bearer` requests to it (`:54-57`). `AppHost.cs:94` passes `Jwt__Key`.
- Left: `LoginRequest` still has no tenant field, so the header is an undocumented contract. A missing or unknown tenant falls through to a 500 rather than 400/404 (`Program.cs:153-154` does nothing when the tenant is not found). No test exercises it.

### H4. Initial board load from the Flight API cannot succeed -> STILL OPEN
- `Web\Program.cs:116-117` still uses `https+http://api`. The resource is `flight-api` (`AppHost.cs:69`). `fids-service` has no `WithReference(flightApi)` (`:90-96`).
- No `client-token` endpoint is mapped anywhere (grep over `src` finds only the caller, `App\Flights\FlightBoardBootstrapper.cs:111`).

### H5. Bootstrapper caches do nothing and it overwrites live data -> STILL OPEN
- `Web\Program.cs:116` is still `AddHttpClient<IFlightBoardBootstrapper, FlightBoardBootstrapper>` (transient), so `_bootstraps`/`_sessions` (`FlightBoardBootstrapper.cs:23-24`) are per instance. The first caller's `ct` is still captured (`:27,88`).

### H6. Resource statuses shift onto the wrong resource -> STILL OPEN
- `App\FieldMappings\FlightFieldMapper.cs:188-196` still skips null values, and `AddResources` (`:113-123`) still matches by index.

### H7. User write endpoints have no permission check; admin pages no role check -> FIXED
- `Web\Endpoints\Identities\UserEndpoints.cs:26,38,53,66,77,88,103,111` all `RequireAuthorization(Permissions.UserManage)`. Display-client, field-mapping and status-mapping groups require the `Admin` role (`DisplayClientEndpoints.cs:11`, `FieldMappingEndpoints.cs:13`, `StatusMappingEndpoints.cs:12`). Pages `Users.razor:3`, `DisplayClients.razor:3`, `FieldMappings.razor:2`, `Signage.razor:2` carry `[Authorize(Roles = "Admin")]`. `AddUserManagement()` registers the permission policy provider and handler (`Web\Program.cs:84`).
- Residual: `ConnectedClientsEndpoints.cs:11` is authentication only (reading the client list, low).

### H8. Permissions never seeded; user audit endpoint cannot run -> CHANGED
- Fixed: `Mig\Seeders\FidsIdentitySeeder.cs:311-327` seeds `Permissions.All` and grants them to `Admin`, idempotently and before the "user exists" early return (`:336`).
- Still open: `GET /api/users/{id}/audits` (`UserEndpoints.cs:105-111`) uses `AuditQueryHandler<User, UserAudit>`, which calls `db.Query<UserAudit>()`. `UserAudit` is not in `FidsDbContext` (`Infrastructure\Persistence\FidsDbContext.cs`; `UserAuditConfiguration` lives in the Shared.Infrastructure assembly, which `ApplyConfigurationsFromAssembly(GetType().Assembly)` does not scan) and the FIDS snapshot has no audit table. It would throw. [unconfirmed]
- Fix: add the audit entity, mapping and migration, or remove the endpoint.

### H9. Gateway routes do not match the backends -> STILL OPEN
- Gateway is not in the AppHost (`AppHost.cs`, no Gateway project). `appsettings.json:76,83,90,97` still use `https://localhost:7001-7004`. Flight serves `/{tenantId}/api/...` while the route matches `/api/flights/**` with no transform. `/api/fids` (`:54`), `/api/textmessages` (`:62`) and `/api/baggagemessages` (`:40`) are still exact paths.

## Medium

| ID | Status | Evidence |
|---|---|---|
| M1 long-lived scoped DbContext | STILL OPEN | `Web\Program.cs:87` registers a scoped context in the circuit; `Signage.razor` and the services still use it. Factory now exists (`IFidsDbContextFactory`) but is used only by the registries. |
| M2 capitalised username cannot log in | CHANGED | Login now compares `u.Username.ToLower() == username` (`Shared...\LoginCommandHandler.cs:19`), so such a user can log in. Duplicate checks are still case-sensitive (`App\Users\FidsUserService.cs:25`, `Shared...\CreateUserCommandHandler.cs:15`), so `Admin` and `admin` can coexist and `FirstOrDefault` picks one. |
| M3 queue loses messages, no scale-out | STILL OPEN | `Web\BackgroundServices\FlightUpdatesConsumer.cs:40` nacks with `requeue: false`; one shared durable queue (`:26`); no retry in `ExecuteAsync` (`:22-46`) or `EagerBoardBootstrapper.cs:13`. |
| M4 boards stale, store grows | STILL OPEN | `App\Flights\FlightBoardStore.cs:50-70`: grace applied at read only, no eviction, no date filter. |
| M5 load and live rules differ; UTC "today" | STILL OPEN | `FlightBoardBootstrapper.cs:19-20,37` (UTC date, only `J` and `SKD`/`XLD`); `App\Signages\PublicSignageReader.cs:14` UTC date. |
| M6 signage content type and size | STILL OPEN | `SignageDialog.razor:93,118` stores client content type; `SignageEndpoints.cs:20` serves it, no `nosniff`, no signature check. |
| M7 signage list loads all blobs | STILL OPEN | `App\Signages\SignageService.cs:11-12` materialises entities, `:60` uses `ImageData.Length` after load. |
| M8 deactivated users keep access | STILL OPEN | No `OnValidatePrincipal` in `Web\Program.cs:45-58`; `tenant.IsActive` not checked in the middleware (`:144-157`) or in `CookieAuthEndpoints.cs`. |
| M9 anonymous board and signage surfaces | STILL OPEN | `Boards\BoardHub.cs:16-38` (error text names tenants and clients), `SignageEndpoints.cs:9-20`, `Program.cs:89-91` `AllowAnyOrigin`; `fids-client.js` has no `withCredentials: false`. |
| M10 gateway limiter unused, query logged | STILL OPEN | No route sets `RateLimiterPolicy`; `GW\Program.cs:140-147` logs `QueryString`. Note `UseRateLimiter` is also after `UseAuthorization` (`:150-152`). |
| M11 no FIDS or Gateway tests | CHANGED | `tests\Aero.Fids.Tests\PersistenceContractTests.cs` has 2 tests (interface shape, no Application-to-Infrastructure reference); `tests\Aero.Architecture.Tests\LayeringTests.cs:50` lists `Aero.Gateway` for layering. Nothing covers `FlightFieldMapper`, `FlightBoardStore`, login, startup or the Gateway. |

## Low

| ID | Status | Evidence |
|---|---|---|
| L1 migrations assembly name | STILL OPEN | `Infrastructure\Persistence\FidsDbContextFactory.cs:12` still `MigrationsAssembly("AeroFlight.Migrations")`; `Mig\FidsDbContextOptionsFactory.cs` uses the real assembly. |
| L2 `/Error` page not mapped | STILL OPEN | `AddRazorPages` (`Program.cs:39`), no `MapRazorPages`. |
| L3 `DemoDisplayClientSeeder` never run | STILL OPEN | Class exists (`Mig\Seeders\DemoDisplayClientSeeder.cs:8`), not registered in `Mig\Program.cs:242-248`. |
| L4 rules keyed by target field only | STILL OPEN | `FlightFieldMapper.cs:32-37` (`rules[mapping.TargetField]`, last wins). |
| L5 uniqueness by check-then-insert | STILL OPEN | `FidsDbContext.cs:78,91` are non-unique indexes for field and status mappings. |
| L6 dialogs swallow exceptions | STILL OPEN | `DisplayClientDialog.razor:136` `catch (Exception)` with no logging. |
| L7 architecture | CHANGED | Fixed: `App` no longer references `Infrastructure` (`Aero.Fids.Application.csproj:11-13`); `IFidsDbContext` is in Application; test enforces it. Still open: user management exists twice (`FidsUserService` and the shared handlers); `RoleEndpoints.MapRoleEndpoints` is still never called from `Program.cs`, though its routes now require `Permissions.RoleManage`. |

## New problems

- **N1 (Medium) Gateway issuer and audience defaults do not match the services.** `GW\appsettings.json:13-24` use `fids-issuer`/`fids-api`, `flight-issuer`; the services issue `AeroFids`/`AeroFids` (`Web\appsettings.json:9-10`) and `AeroFlight` (`Flight\Aero.Flight.Api\appsettings.json:10-11`). Even with keys set, every token would be rejected. Fix: align the values or bind from shared config.
- **N2 (Medium) FIDS has a hard-coded claim name split.** The `tenant` claim is written by the cookie login (`CookieAuthEndpoints.cs:69`) and by `JwtTokenService` (`"tenant"`), read via `FidsClaimTypes.Tenant`. Fine today, but tokens from `JwtTokenService` also emit `role` and `sub`; with the default inbound claim map these become `ClaimTypes.Role`, which the role checks rely on [unconfirmed]. Add a test.
- **N3 (Low) Logout is a plain POST with no antiforgery check.** `CookieAuthEndpoints.cs:36,79-83` binds no form, so no antiforgery metadata applies; a cross-site form can sign a user out (SameSite=Strict on the cookie limits this). Fix: add `.DisableAntiforgery()` explicitly or bind the token.
- **N4 (Low) No brute-force protection on `/login`.** `CookieAuthEndpoints.cs:40-77` has no lockout or rate limit, and the tenant id is a free-text guess target. Fix: add a rate limiter or lockout.
- **N5 (Low) Unknown tenant on the token API gives 500.** `Web\Program.cs:150-155` silently skips resolution when `FindAsync` returns null; the login handler then fails at DbContext creation. Fix: return 400/404 in the middleware.
- **N6 (Low) `ILoginClaimsProvider` is a shared hook that FIDS and Flight do not use.** `Shared\...\LoginSession.cs:17-24` resolves `IEnumerable<ILoginClaimsProvider>`; with none registered it is empty and tokens are unchanged, so no FIDS impact. Only noting that `LoginResponse.Claims` (`LoginResponse.cs:13`) is a new optional field the FIDS token API now returns as null.
