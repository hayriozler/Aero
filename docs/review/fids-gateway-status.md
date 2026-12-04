# Status re-check: FIDS, FIDS migrations, Gateway (2026-12-03, fourth run)

Method: static reading of the working tree at HEAD `c189252` (enforce code style; Scanner contract enums; client apps per tenant) plus the uncommitted and untracked changes in `git status`, after reading `git log c68ec97..HEAD`, `git diff c68ec97 -- src/Fids src/Gateway src/Shared tests/Aero.Fids.Tests tests/Aero.Gateway.Tests`, the previous status report (against `c68ec97`) and the section "Fixed after the agents' snapshot" in `REVIEW-REPORT.md`. Nothing was built, run or tested, and no git state was changed. "[unconfirmed]" marks claims that only a run would settle. Every old finding is checked against the current code: C1-C3, H1-H9, M1-M11, L1-L7, N1-N6 from the 2026-12-02 report and N-1 to N-10 from the previous run. Status is measured against the original finding: FIXED, CHANGED (partly fixed or the problem has moved), STILL OPEN, CANNOT TELL. Most changes since `c68ec97` in this area are renames from the code-style pass (constants and private fields to `_camelCase`). They do not change behaviour and are not listed. Paths are under `D:\SourceCodes\Z&M\Aero`. `Web` = `src\Fids\Aero.Fids.Web`, `App` = `src\Fids\Aero.Fids.Application`, `Infra` = `src\Fids\Aero.Fids.Infrastructure`, `Mig` = `src\Fids\Aero.Fids.Migrations`, `GW` = `src\Gateway\Aero.Gateway`, `Shared` = `src\Shared`.

## Summary

- Of 46 old findings (C1-C3, H1-H9, M1-M11, L1-L7, N1-N6, N-1 to N-10): FIXED 14, CHANGED 8, STILL OPEN 23, CANNOT TELL 1.
- H2 (the circuit tenant race) is now FIXED: `FidsTenantCircuitHandler` sets the tenant before Blazor creates any component. None of N-1 to N-10 has been touched.
- NEW: 8 (N-11 to N-18). Five are Low and three are Info. The new client-secret flow (configuration plus PBKDF2 hash) and the new gateway route are correct as far as a static read can tell.
- Top 3 to do:
  1. **N-1:** the initial board load still runs once per process for each tenant and flight type. After the tenant-local date changes, the new "tomorrow" is never loaded. Flights that get no RabbitMQ update after that never reach the board. Key the load by date, or reload when the date changes.
  2. **One tenant check for every entry point (M8, N-3, N5, N-4, N-11):** only the new circuit handler rejects an inactive tenant. The request middleware, `/login`, the board hub and the singletons still accept inactive or unknown tenants, or tenants in a different case. A rejected circuit leaves the tenant unset, so the page fails with a generic error. Write one helper (exists, active, canonical `tenant.Id`) and use it in the middleware, `/login`, the circuit handler, `BoardHub` and signage.
  3. **M3 + N-2:** a transient error drops a flight update. The message is nacked without requeue and there is no dead-letter queue. The singleton registries also share the first caller's cancellation token, so a screen that disconnects can fail a concurrent consumer message. A failure at startup still stops the host.

## Critical

| ID | Status | Category | Evidence |
|---|---|---|---|
| C1 no login/logout handler | FIXED | Bug | `/login` and `/logout` are mapped (`Web\Endpoints\Identities\CookieAuthEndpoints.cs:18-19`, called from `Web\Program.cs:174`). `<persist-component-state />` is in `Web\Pages\_Host.cshtml:22`. Not tried in a browser [unconfirmed]. |
| C2 nothing provisions or migrates the per-tenant FIDS DB | FIXED | Bug | `src\Tenancy\Aero.Tenant.Migrations\Program.cs:84` writes the FIDS connection-string setting. `Mig\Program.cs:43-60` loops over the active tenants and skips a tenant without the setting with a log entry. The AppHost runs it before FIDS (`src\Aspire\Aero.AppHost\AppHost.cs:83-101`). |
| C3 gateway references missing policies | FIXED | Bug | The gateway authenticates nothing (`GW\Program.cs:8-9`), and no route in `GW\appsettings.json:11-49` names an `AuthorizationPolicy`. |

## High

| ID | Status | Category | Evidence |
|---|---|---|---|
| H1 sync-over-async in the DbContext factory | FIXED | Bug | `Web\FidsTenantResolver.cs:12-16` loads the setting asynchronously. `Infra\DependencyInjection.cs:32-38` only reads it and throws if it is null. |
| H2 tenant not set before child pages resolve services | FIXED | Bug | `Web\FidsTenantCircuitHandler.cs:28-29` resolves the tenant in `OnCircuitOpenedAsync`. Blazor runs that before it adds the root components. It is registered as a scoped `CircuitHandler` (`Web\Program.cs:85`). `MainLayout.razor:35-38` no longer touches the tenant. Not run in a browser [unconfirmed]. See N-11 for what happens when the handler rejects a tenant. |
| H3 `/api/fids-auth` cannot work | CHANGED | Bug | Works for a known tenant: the `X-Tenant-Id` header (`Web\Program.cs:153-154`), the JWT scheme (`:57-70`) and the forward selector (`:52-55`). The header is still an undocumented contract, and an unknown tenant still falls through to `next` (`:166`), which gives a 500 (N5). |
| H4 initial board load from the Flight API cannot succeed | FIXED | Bug | `Web\Program.cs:116-117` uses `https+http://flight-api`. `AppHost.cs:96,100` references and waits for `flight-api`. `src\Flight\Aero.Flight.Api\Program.cs:91` maps `client-token`. The client secret now comes from configuration (`Web\Program.cs:119`, `AppHost.cs:93`), and the tenant migrations store its hash (`AppHost.cs:35`, `Aero.Tenant.Migrations\Program.cs:47-61`). |
| H5 bootstrapper caches do nothing, it overwrites live data | FIXED | Bug | It is a singleton (`Web\Program.cs:120`). Loads run on `_lifetime.Token` (`App\Flights\FlightBoardBootstrapper.cs:68,149`), callers use `WaitAsync(ct)` (`:46`), and rows go through `ApplyIfAbsent` (`:103`). See N-1. |
| H6 resource statuses shift onto the wrong resource | FIXED | Bug | Unchanged since the last run: `App\FieldMappings\FlightFieldMapper.cs` keeps null placeholders, and `tests\Aero.Fids.Tests\FlightFieldMapperTests.cs` covers it. |
| H7 user writes lack permission checks, admin pages lack role checks | FIXED | Security | `Web\Endpoints\Identities\UserEndpoints.cs:26-111` requires `Permissions.UserManage`. The display-client, field-mapping and status-mapping groups require `Admin` (`DisplayClientEndpoints.cs:11`, `FieldMappingEndpoints.cs:13`, `StatusMappingEndpoints.cs:12`). |
| H8 permissions not seeded; audit endpoint cannot run | CHANGED | Bug | Seeding was fixed earlier. Still open: `UserEndpoints.cs:107-111` runs `AuditQuery<User>`, but `Infra\Persistence\FidsDbContext.cs:14-19` has no audit set and the only migration (`Mig\Migrations\20261203114722_InitialCreate.cs`) has no audit table. It would throw [unconfirmed]. |
| H9 gateway routes do not match the backends | FIXED | Bug | The gateway is in the AppHost and references all four backends (`AppHost.cs:118-123`). Routes strip `/flight` and `/fids` (`GW\appsettings.json:30-43`). Tested in `tests\Aero.Gateway.Tests\RoutingTests.cs:52-60`, which now includes `/api/textparser-auth/client-token` (`:57`). |

## Medium

| ID | Status | Category | Evidence |
|---|---|---|---|
| M1 long-lived scoped DbContext per circuit | STILL OPEN | Bug | `Infra\DependencyInjection.cs:32-38` registers a scoped `FidsDbContext`. The scoped services (`Web\Program.cs:103-107`) are injected into pages and live as long as the circuit. |
| M2 capitalised username | CHANGED | Bug | Login compares lowercase (`Shared\Aero.Shared.Application\Handlers\Logins\LoginCommandHandler.cs:17-20`). The duplicate check is case-sensitive (`App\Users\FidsUserService.cs:25`), and so is the unique index (`Infra\Persistence\FidsDbContext.cs:28`, `Mig\Migrations\FidsDbContextModelSnapshot.cs:388-389`). `Admin` and `admin` can both exist, and login takes the first match. |
| M3 queue loses messages, no scale-out | STILL OPEN | Bug | `Web\BackgroundServices\FlightUpdatesConsumer.cs:42` nacks with `requeue: false` and there is no dead-letter queue. All instances share one durable queue (`:28-29`). No `BasicQos`, no retry around `ExecuteAsync` (`:24-48`). `EagerBoardBootstrapper.cs:13` calls the tenant store outside its `try`, so a tenant catalog that is down at startup stops the host. |
| M4 boards stale, store grows | FIXED | Bug | `App\Flights\FlightBoardStore.cs` (`Evict`) and `Web\BackgroundServices\FlightBoardEvictionService.cs` are unchanged apart from renames. Tests are in `FlightBoardStoreTests.cs`. |
| M5 load and live rules differ; UTC "today" | CHANGED | Bug | One window rule (`FlightBoardStore.cs:46-52`) and the tenant-local date (`FlightBoardBootstrapper.cs:69`). Still different: the load asks only for flight type `J` (`FlightBoardBootstrapper.cs:27,80`), while the live path takes every type (`FlightUpdatesConsumer.cs:50-93`) [unconfirmed whether Flight publishes non-`J` flights]. |
| M6 signage content type and size | STILL OPEN | Security | `Web\Pages\Admin\SignageDialog.razor:28` (`Accept="image/*"` allows SVG), `:93` and `:118` store the browser's content type. `Web\Endpoints\Signage\SignageEndpoints.cs:27` serves it anonymously with no `nosniff`. |
| M7 signage list loads all blobs | STILL OPEN | Performance | `App\Signages\SignageService.cs:12` materialises the entities, and `:60` uses `ImageData.Length` after the load. |
| M8 deactivated users keep access | CHANGED | Security | Better: the circuit handler refuses an inactive tenant (`Web\FidsTenantCircuitHandler.cs:52`). Deactivating a user or changing their password revokes refresh tokens (`FidsUserService.cs:48,55,69-70`). Still open: no `OnValidatePrincipal` (`Web\Program.cs:43-56`), so cookies and live circuits stay valid. `IsActive` is not checked in the middleware (`Program.cs:157-158`) or in `/login` (`CookieAuthEndpoints.cs:38-40`). `TenantStore.FindAsync` returns inactive tenants (`Shared\Aero.Shared.Infrastructure\Tenancy\TenantStore.cs:23-24`). |
| M9 anonymous board and signage surfaces | CHANGED | Security | Signage checks existence and `IsActive` (`SignageEndpoints.cs:33-37`). Still open: the hub's error text names the tenant and the client (`Web\Boards\BoardHub.cs:32-34`), an unknown tenant makes it throw (N-3), an inactive image can be fetched by id (`App\Signages\PublicSignageReader.cs:27`), and `AllowAnyOrigin` applies to every endpoint (`Program.cs:88-90,144`). |
| M10 gateway limiter unused, query logged | FIXED | Security | Partitioned limiter (`GW\Program.cs:13-27`). `RateLimiterPolicy: "api"` is on every route, the new one included (`GW\appsettings.json:14,20,26,33,39,46`). The request log has no query string (`GW\Program.cs:48-53`). See N-8 and N-15. |
| M11 no FIDS or Gateway tests | CHANGED | Maintainability | `tests\Aero.Fids.Tests` covers the store, mapper, bootstrapper (including the missing-secret case, `FlightBoardBootstrapperTests.cs:73-75`), signage reader, client token and validators. `RoutingTests.cs` covers the routes. There is still no host-level FIDS test: tenant middleware, `/login`, the new circuit handler (no test names it), the board hub, signage 404s or startup. |
| N1 (prev.) gateway issuer/audience mismatch | FIXED | Bug | Obsolete. The gateway validates no tokens (`GW\Program.cs:8-9`). |
| N2 (prev.) JWT `role`/`sub` claim mapping | CANNOT TELL | Security | `Shared\Aero.Shared.Infrastructure\Services\JwtTokenService.cs:37` emits `role`, and `Web\Program.cs:57-70` relies on the default inbound claim mapping for `RequireRole`. No test covers it, and only a run would confirm it. |

## Low

| ID | Status | Category | Evidence |
|---|---|---|---|
| L1 migrations assembly name | STILL OPEN | Maintainability | `Infra\Persistence\FidsDbContextFactory.cs:11` still has `MigrationsAssembly("AeroFlight.Migrations")` and the default history table. The migrator uses its own assembly and `MigrationHistory` (`Mig\FidsMigrationsConfiguration.cs:18-19`). |
| L2 `/Error` page not mapped | STILL OPEN | Bug | `UseExceptionHandler("/Error")` (`Web\Program.cs:132`), but `Program.cs:172-184` has no `MapRazorPages`. The re-executed `/Error` request therefore matches `MapFallbackToPage("/_Host")` (`:184`) [unconfirmed]. |
| L3 `DemoDisplayClientSeeder` never run | STILL OPEN | Maintainability | Only three seeders are registered and run (`Mig\Program.cs:35-37,68-70`). |
| L4 rules keyed by target field only | FIXED | Bug | `FlightFieldMapper.cs` keys rules by `(Target, FlightType)` with a fallback to the untyped rule. |
| L5 uniqueness by check-then-insert | STILL OPEN | Bug | The indexes for field and status mappings are non-unique (`FidsDbContext.cs:77,90`, `FidsDbContextModelSnapshot.cs:114,148`). |
| L6 dialogs swallow exceptions | STILL OPEN | Maintainability | `Web\Pages\Admin\DisplayClientDialog.razor:136` and `CreateFidsUserDialog.razor:76` (`catch (Exception)` with no logging). |
| L7 architecture | CHANGED | Maintainability | Layering is fixed. User management still exists twice (`FidsUserService` and the shared handlers). `RoleEndpoints.MapRoleEndpoints` (`Web\Endpoints\Identities\RoleEndpoints.cs:18`) is still not called from `Program.cs:172-184`. |
| N3 (prev.) logout without antiforgery | STILL OPEN | Security | `CookieAuthEndpoints.cs:19,64-68` binds no form, so no antiforgery check applies. The `SameSite=Strict` cookie (`Program.cs:48`) limits this. |
| N4 (prev.) no brute-force protection on `/login` | STILL OPEN | Security | `CookieAuthEndpoints.cs:23-46` and `LoginCommandHandler.cs:15-30` have no lockout or limiter. The gateway limiter covers only traffic through `/fids`. |
| N5 (prev.) unknown tenant on the token API gives 500 | STILL OPEN | Bug | `Web\Program.cs:166` calls `next` when `FindAsync` returns null, and the handler's DbContext then throws (`Infra\DependencyInjection.cs:34-36`). |
| N6 (prev.) unused `ILoginClaimsProvider` hook | STILL OPEN | Info | `Shared\Aero.Shared.Application\Handlers\Logins\LoginSession.cs:18,30`. No FIDS impact. |

## Findings from the previous run (N-1 to N-10)

| ID | Status | Severity | Category | Evidence |
|---|---|---|---|---|
| N-1 initial load once per process, a new day is never loaded | STILL OPEN | Medium | Bug | `_bootstraps` keeps a successful load for the life of the process (`FlightBoardBootstrapper.cs:31,43-54`). Entries are removed only on failure (`:48`). The load asks for today and tomorrow (`:69,79`). |
| N-2 registries share the first caller's cancellation token | STILL OPEN | Low | Bug | `DisplayClientRegistry.cs:16`, `FieldMappingRegistry.cs:15` and `StatusMappingRegistry.cs:15` still pass the first caller's `ct` into the cached `LoadAsync`. The hub passes `Context.ConnectionAborted` (`BoardHub.cs:29,52`). The consumer uses them at `FlightUpdatesConsumer.cs:61-62` and nacks without requeue on failure (`:42`). |
| N-3 board hub does not validate the tenant | STILL OPEN | Low | Security | `BoardHub.cs:19,29` passes the raw `?tenant=` on. An unknown or inactive tenant throws from `TenantSettingExtensions.cs:24-26`. The registry caches never expire (`DisplayClientRegistry.cs:16,31`). |
| N-4 tenant id case handled differently between caches | STILL OPEN | Low | Bug | `_bootstraps` and `_failedAt` use the default, case-sensitive comparer (`FlightBoardBootstrapper.cs:31,33`). `_sessions` (`:32`), the store (`FlightBoardStore.cs:38-39`), `TenantTimeZones.cs:17` and the registries ignore case. |
| N-5 cookie sign-in revokes API sessions | STILL OPEN | Low | Bug | `/login` runs the shared handler (`CookieAuthEndpoints.cs:45-46`), which revokes all refresh tokens (`LoginCommandHandler.cs:27`) and issues a new refresh-token row that the cookie flow throws away (`LoginSession.cs:45-47`). |
| N-6 EF sensitive-data logging in Debug builds | STILL OPEN | Low | Security | `Infra\Persistence\FidsDbContextFactory.cs:12-14`. The default log level is `Information` and scopes are on (`Web\appsettings.json:4,9`). |
| N-7 admin UI does not work behind `/fids` | STILL OPEN | Low | Bug | The gateway strips `/fids` (`GW\appsettings.json:37-43`). FIDS uses root paths: `_Host.cshtml:12`, `Login.razor:31`, `MainLayout.razor:15`, `Program.cs:49` [unconfirmed]. |
| N-8 rate limiter partitions on the socket address | STILL OPEN | Low | Best practice | `GW\Program.cs:15-16` uses `Connection.RemoteIpAddress`, and there is no `UseForwardedHeaders` in `GW\Program.cs`. |
| N-9 FIDS database renamed, no migration note | STILL OPEN | Low | Docs | `Infra\Persistence\FidsConnectionStrings.cs:5-8` (old `{tenant}_fids` name) is still there and is referenced nowhere else in `src` or `tests`. No `docs` or README note on the old databases (grep for `_fids` and `AERO_FIDS` finds nothing outside `docs\review`). |
| N-10 no tenant log scope on anonymous board and signage requests | STILL OPEN | Info | Maintainability | The middleware opens a scope only from a claim or from the header on `/api/fids-auth` (`Web\Program.cs:152-161`). `BoardHub.cs:19` and `SignageEndpoints.cs:12,17` take the tenant from the query and open no scope. |

## New findings

### N-11. A rejected circuit tenant gives a generic error, and the request path accepts what the circuit rejects
- Severity: Low. Category: Bug.
- Evidence: for an unknown or inactive tenant, `FidsTenantCircuitHandler.ResolveAsync` logs a warning and returns (`Web\FidsTenantCircuitHandler.cs:51-55`). The circuit goes on with no tenant, so the first page that injects a FIDS service throws "No FIDS connection string is set..." (`Infra\DependencyInjection.cs:34-36`), and the user sees the Blazor error bar. The prerender of the same page runs in the HTTP request, where the middleware does not check `IsActive` (`Web\Program.cs:157-158`, `_Host.cshtml:21` uses `ServerPrerendered`). The page therefore renders once and then fails when the circuit starts [unconfirmed]. The tenant is also checked only when the circuit opens. A tenant deactivated later keeps working in open circuits. Also, `OnAuthenticationStateChanged` (`:33-43`) changes `ITenantContext` but not a `FidsDbContext` the circuit has already created. With cookie auth that event should not fire in practice, so this part is Info.
- Fix: use one check (exists and active) in the middleware, `/login` and the handler, and sign out or redirect to `/login?error=tenant` when it fails, instead of leaving the scope without a tenant.

### N-12. `FlightApiClientSettings` is a record, so its `ToString()` prints the client secret
- Severity: Low. Category: Security.
- Evidence: `App\Flights\FlightApiClientSettings.cs:5` is `public sealed record FlightApiClientSettings(string? ClientSecret)`. The compiler-generated `ToString()` gives `FlightApiClientSettings { ClientSecret = ... }`. Nothing logs it today, but one structured log of the object (for example `{Settings}`), a debugger display or an exception message would leak the secret. That secret gives a `FidsService` token in every tenant (N-14). The rest of the codebase takes care to keep secrets out of logs (`GW\Program.cs:39`, `ClientAppSeeder.cs:9-11`).
- Fix: make it a class, or override `PrintMembers`/`ToString` to hide the value.

### N-13. A missing `FlightApi:ClientSecret` is not detected at startup
- Severity: Low. Category: Best practice.
- Evidence: `Web\Program.cs:119` accepts a null secret. `FlightBoardBootstrapper.cs:152-157` logs a warning and returns null on each login attempt. A failed login is retried after a 10-second cooldown per tenant and flight type (`:26,40,46-49`), so with no secret FIDS runs with empty boards and logs a warning about every 10 seconds per tenant and flight type while screens connect. This matters because the secret has to be set by hand outside the AppHost: it is no longer in the catalog, where FIDS used to read it.
- Fix: fail at startup (or report an unhealthy health check) when `FlightApi:ClientSecret` is missing outside Development, and log the warning once.

### N-14. One `Aero.Fids` secret is shared by every tenant
- Severity: Info. Category: Security.
- Evidence: the tenant migrations write the hash of the same `ClientApps:Fids:Secret` for every tenant (`src\Tenancy\Aero.Tenant.Migrations\Program.cs:47,60-61`), and FIDS sends that one value for every tenant (`FlightBoardBootstrapper.cs:152,159-160`). If the secret leaks, the holder gets the `FidsService` role (`Shared\Aero.Shared.Application\Handlers\Logins\ClientAppRoles.cs:12,16`, flight view) in every airport. Rotating it means re-running the tenant migrations and restarting FIDS together. Until both are done, FIDS logins fail.
- Fix: acceptable for an internal service. Write the rotation order in the README section on client apps (`README.md:52-54`), or derive one secret per tenant if tenant isolation is wanted here too.

### N-15. The anonymous client-token endpoints now cost a PBKDF2 hash per call and reveal valid client ids
- Severity: Low. Category: Security.
- Evidence: `ClientAppManager.VerifyAsync` returns at once for an unknown client or tenant (`Shared\Aero.Shared.Infrastructure\Tenancy\ClientAppManager.cs:17-22`). For a known client it runs a 100,000-iteration PBKDF2 (`Shared\Aero.Shared.Infrastructure\Services\PasswordHasherService.cs:10,29`). The difference in response time shows which client ids exist in a tenant. The endpoint is anonymous (`Shared\Aero.Shared.WebUtilities\EndPoints\AuthEndpoints.cs:59-64`), and through the gateway it is limited only by the shared 300-per-minute bucket per address (`GW\Program.cs:15-21`, `GW\appsettings.json:24-28,30-35`). Direct calls to the services are not limited.
- Fix: run a dummy `Verify` for unknown clients, and add a tighter limiter policy for the `client-token` and login routes, on the gateway and in the services.

### N-16. Every new TextMessageParser path must be added to the gateway, or it goes to Scanner
- Severity: Low. Category: Maintainability.
- Evidence: Scanner owns the catch-all `/api/{**remainder}` (`GW\appsettings.json:44-48`, `Order: 100`). TextMessageParser has three separate `Order: 0` routes under the same `/api` prefix (`:12-28`). Route order is correct today, and `RoutingTests.cs:55-57` covers the three prefixes. But this change itself had to add `textParserAuthRoute`. Without it, `/api/textparser-auth/client-token` would have been sent to Scanner and returned 404 there, with no error at the gateway. Any new TextMessageParser endpoint group has the same risk.
- Fix: give TextMessageParser its own prefix (for example `/textparser/{**remainder}` with `PathRemovePrefix`, like `/flight` and `/fids`), or at least add a comment next to `scannerRoute` naming the routes it must not swallow.

### N-17. The gateway comment on rate limiting and routing is wrong
- Severity: Info. Category: Docs.
- Evidence: `GW\Program.cs:56` says "Rate limiting runs before routing". `WebApplication` adds `UseRouting` at the start of the pipeline when the app does not call it, so routing runs first. It has to: the per-route `RateLimiterPolicy` (`GW\appsettings.json:14-46`) is endpoint metadata that the limiter reads after routing. Rejected calls still never reach a backend, so the behaviour is right and only the comment is wrong.
- Fix: say "Rate limiting runs after route matching and before the proxy, so rejected calls never reach a backend."

### N-18. `Aero.Shared.Infrastructure.csproj` lists a compiled `.cs` file as `None`
- Severity: Info. Category: Maintainability.
- Evidence: the uncommitted change adds `<None Include="Extensions\EntityTypeBuilderAuditExtensions.cs" />` (`Shared\Aero.Shared.Infrastructure\Aero.Shared.Infrastructure.csproj:14`). The SDK already compiles the file through the default `Compile` glob, so the file is in both item groups. It does nothing useful, it looks like an accidental IDE edit, and it sits in the `ItemGroup` with the package references.
- Fix: remove the line.
