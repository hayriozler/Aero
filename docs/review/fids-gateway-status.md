# Status re-check: FIDS, FIDS migrations, Gateway (old report 2026-11-30, re-checked 2026-12-03)

Method: static reading of the tree at HEAD `c68ec97` (log tenant scopes; fix FIDS tenant lookups), after reading `git log 0535272..HEAD` and the diff for `src/Fids`, `src/Gateway`, `src/Shared` and the two test projects. Nothing was built, run or tested, and no git state was changed. "[unconfirmed]" marks claims that only a run would settle. Every old finding is checked against the current code, including N1-N6 from the 2026-12-02 status report. Status is measured against the original finding: FIXED, CHANGED (partly fixed or the problem has moved), STILL OPEN, CANNOT TELL. Paths are under `D:\SourceCodes\Z&M\Aero`. `Web` = `src\Fids\Aero.Fids.Web`, `App` = `src\Fids\Aero.Fids.Application`, `Infra` = `src\Fids\Aero.Fids.Infrastructure`, `Mig` = `src\Fids\Aero.Fids.Migrations`, `GW` = `src\Gateway\Aero.Gateway`, `Shared` = `src\Shared`.

## Summary

- Of 36 old findings (C1-C3, H1-H9, M1-M11, L1-L7, N1-N6): FIXED 13, CHANGED 9, STILL OPEN 13, CANNOT TELL 1.
- NEW: 10 (N-1 to N-10). One is Medium, eight are Low and one is Info.
- M5 was reported FIXED on 2026-12-02. It is now CHANGED: the initial load still asks only for flight type `J`, but the live path takes every type.
- Top 3 to do:
  1. **N-1:** the initial board load runs once per process for each tenant and flight type. After the tenant-local date changes, the new "tomorrow" is never loaded. Flights that get no RabbitMQ update after that never reach the board. Key the load by date, or reload when the date changes.
  2. **M3 + N-2:** a transient error drops a flight update. The message is nacked without requeue and there is no dead-letter queue. The singleton registries also share the first caller's cancellation token, so a screen that disconnects can fail a concurrent consumer message. A failure at startup still stops the host.
  3. **Tenant and user validity (M8, N-3, N5, H2):** the middleware, `/login` and `MainLayout` accept an inactive tenant. An unknown tenant on the token API gives a 500. An unknown tenant on the board hub throws, and a deactivated tenant's screens keep working from cache. The circuit tenant race is still there. Do one tenant check (exists and active) and use it in every entry point.

## Critical

| ID | Status | Category | Evidence |
|---|---|---|---|
| C1 no login/logout handler | FIXED | Bug | `/login` and `/logout` are mapped (`Web\Endpoints\Identities\CookieAuthEndpoints.cs:18-19`, called from `Web\Program.cs:172`). `<persist-component-state />` is now in `Web\Pages\_Host.cshtml:22`, so `Login.razor:76-90` can restore the antiforgery token. Not tried in a browser [unconfirmed]. |
| C2 nothing provisions or migrates the per-tenant FIDS DB | FIXED | Bug | `src\Tenancy\Aero.Tenant.Migrations\Program.cs:67` writes `FIDS.ConnectionString` (database `{tenant}_AERO_FIDS`, `:52`). `Mig\Program.cs:49-72` loops over the active tenants, resolves `FidsDbContext` from a per-tenant scope (`:27-32`, `:51-54`), migrates and seeds. A tenant without the setting is logged and skipped (`:56-60`). The AppHost orders it (`src\Aspire\Aero.AppHost\AppHost.cs:75-92`). |
| C3 gateway references missing policies | FIXED | Bug | The gateway no longer authenticates (`GW\Program.cs:9-10`). No route in `GW\appsettings.json:11-44` names an `AuthorizationPolicy`. |

## High

| ID | Status | Category | Evidence |
|---|---|---|---|
| H1 sync-over-async in the DbContext factory | FIXED | Bug | `Web\FidsTenantResolver.cs:12-16` loads the setting asynchronously. `Infra\DependencyInjection.cs:15-19` only reads it and throws if it is null. |
| H2 tenant not set before child pages resolve services | CHANGED | Bug | Unchanged since the last report. `Web\Shared\MainLayout.razor:51-64` still resolves the tenant in `OnParametersSetAsync` and renders `@Body` (`:35`) at the first incomplete await. When the `TenantStore` cache (5 minutes, `Shared\Aero.Shared.Infrastructure\Tenancy\TenantStore.cs:17,32`) has to reload, the page's DbContext-backed services throw `DependencyInjection.cs:18-19` [unconfirmed]. The tenant's `IsActive` is not checked here either (`:61-63`). |
| H3 `/api/fids-auth` cannot work | CHANGED | Bug | Works for a known tenant: the `X-Tenant-Id` header (`Web\Program.cs:151-152`), the JWT scheme (`:57-70`) and the forward selector (`:52-55`). `LoginRequest` still has no tenant, so the header is an undocumented contract. An unknown tenant falls through (`:153-164`), and resolving `IDataStoreContext` then throws a 500 (see N5). |
| H4 initial board load from the Flight API cannot succeed | FIXED | Bug | `Web\Program.cs:115-116` uses `https+http://flight-api`. `AppHost.cs:87,91` references and waits for `flight-api`. `src\Flight\Aero.Flight.Api\Program.cs:91` maps `client-token`. |
| H5 bootstrapper caches do nothing, it overwrites live data | FIXED | Bug | It is a singleton (`Web\Program.cs:117-118`). Loads run on `_lifetime.Token` (`App\Flights\FlightBoardBootstrapper.cs:70,151`), callers use `WaitAsync(ct)` (`:48`), and rows go through `ApplyIfAbsent` (`:105`). See N-1 for a new problem in the same cache. |
| H6 resource statuses shift onto the wrong resource | FIXED | Bug | `App\FieldMappings\FlightFieldMapper.cs:182` returns `IReadOnlyList<string?>`, keeping null placeholders. The index-aligned use is at `:98-125`. Tests are in `tests\Aero.Fids.Tests\FlightFieldMapperTests.cs`. |
| H7 user writes lack permission checks, admin pages lack role checks | FIXED | Security | `Web\Endpoints\Identities\UserEndpoints.cs:26-111` uses `Permissions.UserManage`. The display-client, field-mapping and status-mapping groups require `Admin` (`DisplayClientEndpoints.cs:11`, `FieldMappingEndpoints.cs:13`, `StatusMappingEndpoints.cs:12`). The admin pages carry `[Authorize(Roles = "Admin")]` (`Users.razor:3`, `DisplayClients.razor:3`, `FieldMappings.razor:2`, `Signage.razor:2`). |
| H8 permissions not seeded; audit endpoint cannot run | CHANGED | Bug | Seeding was fixed earlier. Still open: `UserEndpoints.cs:105-111` resolves `AuditQueryHandler<User, UserAudit>` (`Shared\Aero.Shared.WebUtilities\DependencyInjections\UserManagementServiceCollectionExtensions.cs:40`), which queries `UserAudit`. `Infra\Persistence\FidsDbContext.cs:15-20` has no audit set, and the new `20261203114722_InitialCreate` has no audit table (no "Audit" anywhere under `src\Fids` except the endpoints). It would throw [unconfirmed]. |
| H9 gateway routes do not match the backends | FIXED | Bug | The gateway is in the AppHost (`AppHost.cs:109-114`). Routes strip `/flight` and `/fids` (`GW\appsettings.json:24-37`) and send them to service-discovery names (`:45-58`). Tested in `tests\Aero.Gateway.Tests\RoutingTests.cs:51-60`. |

## Medium

| ID | Status | Category | Evidence |
|---|---|---|---|
| M1 long-lived scoped DbContext per circuit | STILL OPEN | Bug | `Infra\DependencyInjection.cs:15-19` registers a scoped `FidsDbContext`. The scoped services (`Web\Program.cs:102-106`) are injected into pages such as `Signage.razor:4` and live as long as the circuit. |
| M2 capitalised username | CHANGED | Bug | Login compares lowercase (`Shared\Aero.Shared.Application\Handlers\Logins\LoginCommandHandler.cs:17-20`). The duplicate check is still case-sensitive (`App\Users\FidsUserService.cs:25`), and so is the unique index (`Mig\Migrations\FidsDbContextModelSnapshot.cs:388-389`). `Admin` and `admin` can both exist, and login takes the first match. |
| M3 queue loses messages, no scale-out | STILL OPEN | Bug | `Web\BackgroundServices\FlightUpdatesConsumer.cs:42` nacks with `requeue: false` and there is no dead-letter queue. All instances share one durable queue (`:28-29`). There is no `BasicQos`. `ExecuteAsync` has no retry (`:24-48`). `EagerBoardBootstrapper.cs:13` calls the tenant store outside its `try`, so a tenant DB that is down at startup stops the host. See also N-2. |
| M4 boards stale, store grows | FIXED | Bug | `App\Flights\FlightBoardStore.cs:115-136` (`Evict`). `Web\BackgroundServices\FlightBoardEvictionService.cs:47-68` evicts every minute and pushes removals. Tests are in `FlightBoardStoreTests.cs`. |
| M5 load and live rules differ; UTC "today" | CHANGED | Bug | Fixed: one window rule (`FlightBoardStore.cs:46-52`), the tenant-local date (`FlightBoardBootstrapper.cs:71`, `PublicSignageReader.cs:16`) and no status filter on load. Still different: the load asks only for flight type `J` (`FlightBoardBootstrapper.cs:29,82`). The live path applies every update with no type filter (`FlightUpdatesConsumer.cs:50-93`). After a restart, non-`J` flights are missing until they change [unconfirmed whether Flight publishes non-`J` flights]. |
| M6 signage content type and size | STILL OPEN | Security | `Web\Pages\Admin\SignageDialog.razor:28` (`Accept="image/*"` allows SVG), `:93` and `:118` store the browser's content type. `Web\Endpoints\Signage\SignageEndpoints.cs:27` serves it anonymously, with no `nosniff` and no signature check. |
| M7 signage list loads all blobs | STILL OPEN | Performance | `App\Signages\SignageService.cs:12` materialises the entities, and `:60` uses `ImageData.Length` after the load. |
| M8 deactivated users keep access | CHANGED | Security | Better: deactivating a user or changing their password revokes refresh tokens (`FidsUserService.cs:48,55,69-70`). Still open: there is no `OnValidatePrincipal` (`Web\Program.cs:43-56`), so cookies and live circuits stay valid. `TenantInfo.IsActive` is not checked in the middleware (`Program.cs:155-156`), in `/login` (`CookieAuthEndpoints.cs:38-41`) or in `MainLayout.razor:61-63`. `ITenantStore.FindAsync` returns inactive tenants (`TenantStore.cs:23-24`). |
| M9 anonymous board and signage surfaces | CHANGED | Security | Fixed: signage returns 404 for an unknown or inactive tenant (`SignageEndpoints.cs:13-16,33-37`). Still open: the board hub's error text names the tenant and client (`Web\Boards\BoardHub.cs:32-35`), and an unknown tenant makes it throw (N-3). An inactive image can be fetched by id, because there is no `IsActive` filter (`App\Signages\PublicSignageReader.cs:27`). `AllowAnyOrigin` applies to every endpoint (`Program.cs:88-89,142`). `fids-client.js:155` calls `.withUrl(hubUrl)` without `withCredentials: false` [unconfirmed]. |
| M10 gateway limiter unused, query logged | FIXED | Security | Partitioned limiter (`GW\Program.cs:14-28`), `RateLimiterPolicy: "api"` on every route (`GW\appsettings.json:14,20,26,33,40`), and the request log has no query string (`GW\Program.cs:49-54`). See N-8. |
| M11 no FIDS or Gateway tests | CHANGED | Maintainability | `tests\Aero.Fids.Tests` now has about 60 tests (store, mapper, bootstrapper, signage reader, token revocation, validators, roles), and `tests\Aero.Gateway.Tests\RoutingTests.cs` has 4 test methods. There is still no host-level test for FIDS: tenant middleware, `/login`, the board hub, signage 404s or startup. |
| N1 (prev.) gateway issuer/audience mismatch | FIXED | Bug | Obsolete. The gateway validates no tokens (`GW\Program.cs:9-10`), and `GW\appsettings.json` has no JWT section. |
| N2 (prev.) JWT `role`/`sub` claim mapping | CANNOT TELL | Security | `Shared\Aero.Shared.Infrastructure\Services\JwtTokenService.cs:37` emits `role`, and `Web\Program.cs:57-70` relies on the default inbound claim mapping for `RequireRole`. No test covers it, and only a run would confirm it. |

## Low

| ID | Status | Category | Evidence |
|---|---|---|---|
| L1 migrations assembly name | STILL OPEN | Maintainability | `Infra\Persistence\FidsDbContextFactory.cs:11` still has `MigrationsAssembly("AeroFlight.Migrations")` and the default history table. The migrator uses its own assembly and `MigrationHistory` (`Mig\FidsMigrationsConfiguration.cs:16-19`). |
| L2 `/Error` page not mapped | STILL OPEN | Bug | `UseExceptionHandler("/Error")` (`Web\Program.cs:130`), but `Program.cs:170-182` has no `MapRazorPages`. |
| L3 `DemoDisplayClientSeeder` never run | STILL OPEN | Maintainability | Only three seeders are registered and run (`Mig\Program.cs:35-37,68-70`). |
| L4 rules keyed by target field only | FIXED | Bug | `FlightFieldMapper.cs:11,37,51-52` key rules by `(Target, FlightType)`, with a fallback to the untyped rule. |
| L5 uniqueness by check-then-insert | STILL OPEN | Bug | The snapshot indexes for field and status mappings are non-unique (`FidsDbContextModelSnapshot.cs:114,148`). |
| L6 dialogs swallow exceptions | STILL OPEN | Maintainability | `Web\Pages\Admin\DisplayClientDialog.razor:136` and `CreateFidsUserDialog.razor:76` (`catch (Exception)` with no logging). |
| L7 architecture | CHANGED | Maintainability | The layering is fixed. User management still exists twice (`FidsUserService` and the shared handlers). `RoleEndpoints.MapRoleEndpoints` (`RoleEndpoints.cs:18`) is still not called from `Program.cs:170-182`. |
| N3 (prev.) logout without antiforgery | STILL OPEN | Security | `CookieAuthEndpoints.cs:19,64-68` binds no form, so no antiforgery check applies. The cookie is `SameSite=Strict` (`Program.cs:48`), which limits this. |
| N4 (prev.) no brute-force protection on `/login` | STILL OPEN | Security | `CookieAuthEndpoints.cs:23-46` and `LoginCommandHandler.cs:17-23` have no lockout or limiter. The gateway limiter covers only traffic through `/fids` (`GW\appsettings.json:31-37`), not direct calls to `fids-service`. |
| N5 (prev.) unknown tenant on the token API gives 500 | STILL OPEN | Bug | `Web\Program.cs:153-164` calls `next` when `FindAsync` returns null, and the handler's DbContext then throws (`Infra\DependencyInjection.cs:18-19`). |
| N6 (prev.) unused `ILoginClaimsProvider` hook | STILL OPEN | Info | `Shared\Aero.Shared.Application\Handlers\Logins\LoginSession.cs:18,27-32`. No FIDS impact. |

## New findings

### N-1. The initial board load happens once per process, so a new day is never loaded
- Severity: Medium. Category: Bug.
- Evidence: a successful load stays in `_bootstraps` for the life of the process (`App\Flights\FlightBoardBootstrapper.cs:33,45-56`). Entries are removed only on failure (`:50`). The load asks for today and tomorrow in the tenant time zone (`:71,81-83`). Once the date rolls over, the store's window moves (`FlightBoardStore.cs:46-52`) and eviction drops the earlier day (`:115-136`). The new "tomorrow" is never fetched, so it holds only flights that received a RabbitMQ update after the load. After a day or two of uptime, unchanged flights are missing from every board [unconfirmed: depends on how often Flight publishes each flight].
- Fix: key the bootstrap by `(tenant, flightType, tenant-local date)`, or let the eviction service clear the entry and reload when the date changes.

### N-2. The singleton registries share the first caller's cancellation token
- Severity: Low. Category: Bug.
- Evidence: `DisplayClientRegistry.cs:16`, `FieldMappingRegistry.cs:15` and `StatusMappingRegistry.cs:15` cache `LoadAsync(id, ct)` with the first caller's token. A board connection passes `Context.ConnectionAborted` (`BoardHub.cs:29,51`). If that screen disconnects during the load, every concurrent waiter for that tenant fails. That includes `FlightUpdatesConsumer` (`FlightUpdatesConsumer.cs:61-62`), which then nacks the update without requeue (`:42`). The bootstrapper had the same problem and was fixed (`FlightBoardBootstrapper.cs:48,70`).
- Fix: load with `CancellationToken.None` or an application-lifetime token, and have callers use `await task.WaitAsync(ct)`.

### N-3. The board hub does not validate the tenant the way signage does
- Severity: Low. Category: Security.
- Evidence: `BoardHub.cs:19,29` passes the raw `?tenant=` to `DisplayClientRegistry`. For an unknown or inactive tenant, `TenantSettingExtensions.cs:24-26` throws `InvalidOperationException` out of `OnConnectedAsync`. The connection is aborted with an error log on each attempt, while a known tenant gets the "No display client named..." message (`BoardHub.cs:32-35`), so a caller can tell the two apart. A tenant deactivated after its display clients were cached keeps being served, because the registry caches never expire (`DisplayClientRegistry.cs:16,31`). The consumer also keeps applying updates for it (`FlightUpdatesConsumer.cs:52-62`). The signage endpoints already check existence and `IsActive` (`SignageEndpoints.cs:33-37`).
- Fix: look the tenant up in `ITenantStore`, require `IsActive`, use `tenant.Id` from then on, and send one generic `boardError` before `Context.Abort()`.

### N-4. Tenant id case is handled differently between the caches
- Severity: Low. Category: Bug.
- Evidence: `_bootstraps` and `_failedAt` use the default, case-sensitive tuple comparer (`FlightBoardBootstrapper.cs:33,35`). `_sessions` (`:34`), `FlightBoardStore` (`:38-39`), `TenantTimeZones.cs:17` and the registries are `OrdinalIgnoreCase`. Tenants are created as `AYT` and `SAW` (`Aero.Tenant.Migrations\Program.cs:44-45`), and the hub uses whatever case the screen sends (`BoardHub.cs:19,49,51`). A screen using `ayt` triggers a second full load, which calls `/ayt/api/flights` (`FlightBoardBootstrapper.cs:81`), and is listed under `ayt` in connected clients.
- Fix: canonicalise to `TenantInfo.Id` at every entry point (see N-3), and use one comparer.

### N-5. Cookie sign-in revokes the user's API sessions and stores unused refresh tokens
- Severity: Low. Category: Bug.
- Evidence: `/login` runs the shared `LoginCommandHandler` (`CookieAuthEndpoints.cs:45-46`). That handler revokes all of the user's refresh tokens (`LoginCommandHandler.cs:27`) and issues a JWT plus a new refresh-token row (`LoginSession.cs:34-48`), which the cookie flow throws away. Signing in to the admin UI therefore ends that user's `/api/fids-auth` sessions at their next refresh, and each cookie login leaves a dead refresh token behind.
- Fix: give the cookie flow a credential check that does not issue or revoke tokens, or document the behaviour.

### N-6. EF sensitive-data logging in Debug builds, now with tenant scopes
- Severity: Low. Category: Security.
- Evidence: every FIDS context, the scoped one included, comes from `FidsDbContextFactory.Create`, which calls `EnableSensitiveDataLogging()` under `#if DEBUG` (`Infra\Persistence\FidsDbContextFactory.cs:12-14`). The default log level is `Information` and scopes are on (`Web\appsettings.json:4,10`). EF command logs then include parameter values, such as password hashes on user create and refresh-token hashes on login. Locally they are shipped to the Aspire dashboard/OTel [unconfirmed].
- Fix: enable it only by an explicit config switch, or raise `Microsoft.EntityFrameworkCore.Database.Command` to `Warning`.

### N-7. The FIDS admin UI does not work behind the gateway's `/fids` prefix
- Severity: Low. Category: Bug.
- Evidence: the gateway strips `/fids` (`GW\appsettings.json:31-37`), but FIDS sets no path base. It uses root paths: `<base href="~/" />` (`_Host.cshtml:12`), `action="/login"` (`Login.razor:31`), `action="/logout"` (`MainLayout.razor:20`) and `LoginPath = "/login"` (`Program.cs:49`). Through the gateway these resolve to `/login`, which no gateway route matches. Board and signage clients are fine because they take a `baseUrl` (`fids-client.js:131`, `fids-signage.js:28,55`) [unconfirmed].
- Fix: document that `/fids` is for API and screen clients only, or forward the prefix and call `UsePathBase` in FIDS.

### N-8. The gateway rate limiter partitions on the socket address
- Severity: Low. Category: Best practice.
- Evidence: the partition key is `Connection.RemoteIpAddress` (`GW\Program.cs:16-17`) and there is no `UseForwardedHeaders`. Behind an ingress or load balancer, every caller shares one 300-per-minute bucket. All screens at an airport behind one NAT also share one bucket. This matters here because board negotiation and signage polling go through `/fids` [unconfirmed: depends on deployment].
- Fix: configure forwarded headers with known proxies, and consider partitioning by tenant or client for the screen routes.

### N-9. The FIDS database was renamed and its migrations reset, with no migration note
- Severity: Low. Category: Docs.
- Evidence: the tenant catalog now points FIDS at `{tenant}_AERO_FIDS` (`Aero.Tenant.Migrations\Program.cs:52,67`). Before, the database was `{tenant}_fids` (`FidsConnectionStrings.ForTenant`, used by the old `Mig\Program.cs`). The migrations were reset to one `20261203114722_InitialCreate`. Existing environments get a new, freshly seeded database. Their users, display clients, signage and mappings stay in the old database. `Infra\Persistence\FidsConnectionStrings.cs:5-8` is now unused.
- Fix: delete `FidsConnectionStrings`, and add a note to `docs/` or the README on copying or dropping the old databases.

### N-10. No tenant log scope on anonymous board and signage requests
- Severity: Info. Category: Maintainability.
- Evidence: the middleware opens a "Tenant {TenantId}" scope only from a claim, or from the header on `/api/fids-auth` (`Web\Program.cs:150-159`). The board hub and the signage endpoints take the tenant from the query (`BoardHub.cs:19`, `SignageEndpoints.cs:12,17`), so their logs, including N-3's exceptions, carry no tenant. The bootstrapper's scope (`FlightBoardBootstrapper.cs:63`) covers only its own load.
- Fix: open `BeginTenantScope` in `BoardHub.OnConnectedAsync` and in the signage handlers once the tenant is validated.
