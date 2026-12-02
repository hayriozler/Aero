# Code review: FIDS, FIDS migrations, Gateway

Method: static reading only. Nothing was built, run or tested, and no repository file was changed. "Confirmed" means the defect follows from code I read. Where it also depends on framework behaviour that I did not execute, it says "not run".

Paths are relative to `D:\SourceCodes\Z&M\Aero`. `Web` = `Fids\Aero.Fids.Web`, `App` = `Fids\Aero.Fids.Application`.

## Critical

### C1. The admin UI has no login or logout handler
- **Where:** `Web\Pages\Login.razor:31`, `Web\Shared\MainLayout.razor:19`, `Web\Program.cs:145`, `Web\Pages\_Host.cshtml`
- **Failure:** The forms post to `/login` and `/logout`. Neither is mapped. Only the JSON endpoints under `/api/fids-auth` exist. Nothing in FIDS calls `SignInAsync` or issues the `tenant` claim. `POST /login` falls through to the `_Host` fallback page, so no one can ever sign in.
- **Also:** `Login.razor:73-95` relies on `PersistentComponentState`, but `_Host.cshtml` has no `<persist-component-state />` tag. The antiforgery token will not survive the switch to the interactive circuit (not run).
- **Fix:** Add `/login` and `/logout` endpoints, as `Flight\Aero.Flight.Web\Endpoints\Auth\AuthEndpoints.cs` does. Resolve the tenant from the posted `TenantId` before resolving `FidsDbContext`, sign in with `tenant`, name and role claims, validate `ReturnUrl` as local, and add the persist tag.

### C2. Nothing provisions `FIDS.ConnectionString` or migrates the per-tenant database
- **Where:** `Web\Program.cs:64-72`, all four `App\*Registry.cs` and `PublicSignageReader.cs:31`, `Host\AppHost.cs:54-61`
- **Failure:** Every FIDS database access needs the tenant interface setting `FIDS.ConnectionString`. No project in `Aero.slnx` writes it. The only writer is the loose `Migrations\Program.cs:110-113`, which is outside the solution's migration projects. The AppHost migrates and seeds one shared `fids` database. `FidsConnectionStrings.ForTenant` (`{tenant}_fids`) is never called. On a fresh environment, every page, hub connection and queue message throws "No 'FIDS.ConnectionString' configured".
- **Not confirmed:** whether existing databases already hold the setting from the old migrator.
- **Fix:** Make `Aero.Fids.Migrations` loop over tenants, create and migrate each FIDS database, seed it and upsert the setting. Pass it the tenant connection string and encryption key from the AppHost.

### C3. The Gateway references authorization policies that do not exist
- **Where:** `Gateway\appsettings.json:31,38,45,52,59,66`, `Gateway\Program.cs:72-104`
- **Failure:**
  - Routes use `ScannerPolicy` and `SharedPolicy`. Code defines only `ScannerJwt`, `FlightJwt` and `FidsJwt`. YARP validates policy names when it loads configuration, so startup fails (not run).
  - The conditions are inconsistent. The Scanner and Flight policies are added only when the key is **empty** (lines 73, 81). The Fids block is duplicated (lines 89-104).
  - With all keys empty, as committed, `AddAuthentication` is never called, yet `UseAuthentication` runs (line 152). That also fails at startup (not run).
  - The default scheme `Bearer` is never registered, so `ctx.User` stays anonymous outside policy evaluation.
- **Fix:** Require the keys and fail fast. Register the schemes once. Define `ScannerPolicy` and `SharedPolicy` (the latter listing the Flight and FIDS schemes).

## High

### H1. Sync-over-async in the `FidsDbContext` factory can deadlock a Blazor circuit
- **Where:** `Web\Program.cs:64-71`, `Shared\Aero.Shared.Application\Managers\InterfaceSettingsManager.cs:37-57`
- **Failure:** Components inject services that depend on `FidsDbContext`, so the factory runs on the renderer's synchronization context. When the 5-minute settings cache has expired, `.GetAwaiter().GetResult()` blocks that context while the awaits inside `FindAsync` try to resume on it. The circuit hangs. This is intermittent and appears only after the cache expires (not run).
- **Fix:** Do not do I/O in a DI factory. Inject an async context factory (`CreateAsync(ct)`) into services, or resolve the connection string into the tenant context during async tenant resolution.

### H2. The tenant is not guaranteed to be set before child pages resolve their services
- **Where:** `Web\Shared\MainLayout.razor:50-63`, `Web\Program.cs:67-69`
- **Failure:** The layout renders `@Body` at the first incomplete await. If `TenantStore.FindAsync` has to reload, the page is created and its `[Inject]` services are resolved with `TenantId == ""`. The factory throws and the circuit dies. It works while the cache is warm, so it fails randomly.
- **Fix:** Set the tenant in a `CircuitHandler`, or do not render `@Body` until the tenant is resolved.

### H3. The `/api/fids-auth` endpoints cannot work
- **Where:** `Web\Program.cs:40-50,128-138,145`, `Shared\Aero.Shared.Contracts\Requests\LoginRequest.cs:3`
- **Failure:** `login`, `refresh` and `logout` are anonymous, so no tenant is resolved. Resolving `IDataStoreContext` then throws and the response is 500. `LoginRequest` has no tenant field. Even if a JWT were issued, FIDS registers only cookie authentication, so no endpoint accepts it.
- **Fix:** Put the tenant in the route (`/{tenantId}/api/...`) with resolution middleware, and add a JWT bearer scheme to the API groups. Otherwise remove the endpoints.

### H4. The initial board load from the Flight API cannot succeed
- **Where:** `Web\Program.cs:100-101`, `Host\AppHost.cs:77,89-95`, `App\Flights\FlightBoardBootstrapper.cs:110-111`, `Flight\Aero.Flight.Api\Program.cs:86-108`
- **Failure:**
  - The base address is `https+http://api`. The resource is named `flight-api`, and `fids-service` has no `WithReference(flightApi)`.
  - The bootstrapper posts to `/{tenantId}/api/auth/client-token`. No such endpoint is mapped. `ClientTokenCommandHandler` is registered, but shared `MapAuthEndpoints` maps only login, refresh, change-password and logout.
  - The errors are logged and swallowed, so boards just start empty.
- **Fix:** Use `https+http://flight-api`, add the reference, and map the client-token endpoint.

### H5. The bootstrapper's caches do nothing, and it overwrites live data
- **Where:** `Web\Program.cs:100`, `App\Flights\FlightBoardBootstrapper.cs:23-27,64-66`, `Web\Boards\BoardHub.cs:14,51`
- **Failure:** `AddHttpClient<TInterface,TImpl>` registers a transient, so `_bootstraps` and `_sessions` are new each time. Every screen connection logs in again, reloads all of today's flights and calls `store.Apply`. REST rows replace newer RabbitMQ state: resource statuses become null (so rule-filtered resources vanish), codeshare designators drop to one, and the status grace timers can restart.
- **Trap when fixing:** A plain move to singleton makes failures permanent. `BootstrapAsync` swallows exceptions and a null session stays cached. The first caller's `CancellationToken` is also shared by all waiters (lines 27, 88).
- **Fix:** Keep the state in a singleton coordinator that uses `IHttpClientFactory`. Evict failed or null tasks, run the load with an application-lifetime token, and have callers use `WaitAsync(ct)`.

### H6. Resource statuses and display codes shift onto the wrong resource
- **Where:** `App\FieldMappings\FlightFieldMapper.cs:113-123,185-199`
- **Failure:** `GetMultiValue` skips array elements whose value is null, then `AddResources` matches the lists by index. For gates `[A12 (statusCode null), A14 ("O")]` the statuses list is `["O"]`, so A12 shows Open and A14 has none. Counter display codes shift the same way. Airline codes and flight numbers have the same weakness.
- **Fix:** Resolve code, status and display code from the same array element, or keep null placeholders.

### H7. User write endpoints have no permission check, and admin pages have no role check
- **Where:** `Web\Endpoints\Identities\UserEndpoints.cs:40,55,68,79`, `Web\Pages\Admin\Users.razor:3` (also `DisplayClients.razor:3`, `FieldMappings.razor:2`, `Signage.razor:2`)
- **Failure:** Create user, update user, assign role and remove role require only authentication. Any signed-in account, including one with no roles, can create accounts and grant `Admin`. Through the pages it can also reset anyone's password. The display-client, field-mapping and status-mapping API groups are likewise authentication only (`DisplayClientEndpoints.cs:11`, `FieldMappingEndpoints.cs:13`, `StatusMappingEndpoints.cs:12`).
- **Fix:** Apply `RequireAuthorization(Permissions.UserManage)` at group level and `[Authorize(Roles = FidsRoles.Admin)]` on admin pages and API groups. Consider a fallback policy.

### H8. Permissions are never seeded, and the user audit endpoint cannot run
- **Where:** `Migrations\Aero.Fids.Migrations\Seeders\FidsIdentitySeeder.cs:15-34`, `UserEndpoints.cs:26,38,103,105-111`, `Fids\Aero.Fids.Infrastructure\Persistence\FidsDbContext.cs:20-110`
- **Failure:** No `Permission` or `RolePermission` rows are created. `PermissionAuthorizationHandler` therefore grants nothing, and list, get, delete and audit return 403 even for admin (while the unguarded writes in H7 succeed). `GET /api/users/{id}/audits` queries `UserAudit`, which is not in the model or the migration, so it would throw.
- **Fix:** Seed `Permissions.All` for `Admin`, idempotently and separately from the "user already exists" early return. Add the audit mapping and interceptor, or remove the endpoint.

### H9. Gateway routes do not match the backends
- **Where:** `Gateway\appsettings.json:43-100`, `Flight\Aero.Flight.Api\Program.cs:86`, `Host\AppHost.cs`
- **Failure:**
  - The Flight API serves `/{tenantId}/api/flights`; the gateway matches `/api/flights/**` with no transform.
  - `/api/fids` matches no FIDS endpoint, and FIDS uses cookies, not the gateway's JWT.
  - `/api/textmessages` and `/api/baggagemessages` match the exact path only.
  - Cluster ports 7001-7004 differ from the services' launch settings (for example 7036, 7055, 7156).
  - The gateway is not in the AppHost, so the service discovery resolver has nothing to resolve.
- **Fix:** Add the gateway to the AppHost, use service names as destinations, and align the paths and transforms.

## Medium

### M1. A long-lived scoped `DbContext` is shared by a whole circuit
- **Where:** `Web\Program.cs:64,90-94`, `Web\Pages\Admin\Signage.razor:27,85-96`
- **Failure:** Two quick switch toggles can raise "A second operation was started on this context instance". A failed `SaveChanges` leaves entities tracked, so later unrelated saves fail again. Tracked queries return stale values after another admin edits them.
- **Fix:** Create one context per operation from an async factory (this also solves H1 and H2).

### M2. A username with capital letters can never log in
- **Where:** `App\Users\FidsUserService.cs:25,31`, `Shared\Aero.Shared.Application\Handlers\Users\CreateUserCommandHandler.cs:15-18`, `Handlers\Logins\LoginCommandHandler.cs:16-19`
- **Failure:** Creation stores the username as typed. Login lowercases the input and compares case-sensitively in PostgreSQL. This applies once C1 reuses that handler.
- **Fix:** Normalize in `User.Create`, and in the duplicate check and seeder.

### M3. Queue consumption loses messages and does not scale out
- **Where:** `Web\BackgroundServices\FlightUpdatesConsumer.cs:24-45`
- **Failure:** Any transient error (tenant database briefly down) is nacked with `requeue: false` and no dead-letter exchange, so the update is lost. All instances share one durable queue, so each instance receives only part of the updates, and SignalR has no backplane. If RabbitMQ or the tenant database is unavailable at startup, an unhandled exception in `ExecuteAsync` (also `EagerBoardBootstrapper.cs:13`) stops the host.
- **Fix:** Add a dead-letter queue and bounded retry. Use a queue per instance, or one instance plus a backplane. Retry startup.

### M4. Boards go stale and the store grows without limit
- **Where:** `App\Flights\FlightBoardStore.cs:23-71`, `FlightUpdatesConsumer.cs:69-83`
- **Failure:** The grace window is applied only when reading. Connected screens never get a removal event, so departed or landed flights stay until reconnect. Entries are never deleted, so cancelled and earlier-day flights accumulate and reappear on boards. There is no date filter.
- **Fix:** Add a periodic eviction service that also pushes removals or fresh snapshots.

### M5. The initial load and live updates apply different rules
- **Where:** `FlightBoardBootstrapper.cs:19-20,37,44-45`, `PublicSignageReader.cs:14`
- **Failure:** The load takes only passenger flights (`J`) with status `SKD`/`XLD`; queue deltas add every type and status. After a restart, boarding and delayed-in-progress flights are missing. "Today" is the UTC date, so near local midnight the board and signage show the wrong day.
- **Fix:** Share one filter, and compute the date in the tenant time zone.

### M6. Uploaded signage can carry script and is served anonymously
- **Where:** `Web\Pages\Admin\SignageDialog.razor:28,87-95,118`, `App\Signages\SignageService.cs:49-56`, `Web\Endpoints\Signage\SignageEndpoints.cs:12-20`
- **Failure:** The client-supplied content type is stored and echoed back. An SVG or HTML upload opened directly runs script on the FIDS origin. A file over 8 MB throws in the change handler, which is not caught and ends the circuit.
- **Fix:** Allow only PNG, JPEG and WebP verified by signature, send `X-Content-Type-Options: nosniff`, and handle the size error.

### M7. Signage listing loads every image blob
- **Where:** `App\Signages\SignageService.cs:11-12,59-60`
- **Failure:** `ListAsync` materializes all `ImageData` just to report its length, on each page load and toggle.
- **Fix:** Project in the query (`ImageData.Length` is translatable) and add a row limit.

### M8. Deactivated or deleted users keep access
- **Where:** `Web\Program.cs:41-48,133-135`
- **Failure:** There is no `OnValidatePrincipal` and no revalidating authentication state provider. The cookie and open circuits remain valid after deactivation or role removal. `tenant.IsActive` is not checked. A user can also deactivate their own account or the last admin (`FidsUserService.cs:40-70`).
- **Fix:** Revalidate the principal and circuit periodically, check the tenant flag, and protect the last admin.

### M9. Anonymous board and signage surfaces
- **Where:** `BoardHub.cs:16-38`, `SignageEndpoints.cs:9-20`, `Web\Program.cs:74-76,123`
- **Failure:**
  - Anyone who knows a tenant id and display name gets its data, and error messages help enumeration.
  - An unknown tenant gives 500 instead of 404.
  - Inactive images are retrievable by sequential id.
  - Cross-origin screens will likely fail SignalR negotiation: the JS client sends credentials by default (`wwwroot\js\fids-client.js` does not set `withCredentials: false`), which `AllowAnyOrigin` cannot allow (not run).
- **Fix:** Issue a per-screen key, return 404 for unknown tenants, apply CORS only to the public endpoints, and set `withCredentials: false` or list origins.

### M10. The Gateway rate limiter is never applied, and query strings are logged
- **Where:** `Gateway\Program.cs:107-119,142-150`, `appsettings.json:28-70`
- **Failure:** No route sets `RateLimiterPolicy: "api"`, so nothing is limited. If applied, it is one bucket for all clients. The full query string is logged, including any `access_token`.
- **Fix:** Use a partitioned limiter, assign it to routes, and redact query values.

### M11. There are no tests for FIDS or the Gateway
- **Where:** `Aero.slnx` (only `Aero.TextMessageParser.Api.Tests`)
- **Failure:** C1, C3, H3, H6 and H8 would each be caught by a basic test.
- **Fix:** Add unit tests for `FlightFieldMapper`, `StatusMapper`, `FlightBoardStore` and the projector, and `WebApplicationFactory` smoke tests for startup, login and authorization.

## Low

- **L1.** `Fids\Aero.Fids.Infrastructure\Persistence\IFidsDbContextFactory.cs:15`: `MigrationsAssembly("AeroFlight.Migrations")` and the history table differ from `Aero.Fids.Migrations\FidsDbContextOptionsFactory.cs`. Any runtime migration check would be wrong. Align or remove.
- **L2.** `Web\Program.cs:111`: `/Error` is a Razor Page but `MapRazorPages` is not called, so the fallback serves `_Host` instead. Add `app.MapRazorPages()`.
- **L3.** `Aero.Fids.Migrations\Program.cs:28-44`: `DemoDisplayClientSeeder` is never registered or run.
- **L4.** `App\FieldMappings\FlightFieldMapper.cs:32-37`: rules are keyed by target field only, so a rule set on an Arrival row also applies to Departure, and the last row wins.
- **L5.** `FidsDbContext.cs:74-89`: "one mapping per key" is enforced only by check-then-insert. A unique index with `.AreNullsDistinct(false)` (PostgreSQL 15+) would enforce it. Length limits are not validated either, so long input surfaces as 500.
- **L6.** Admin dialogs catch `Exception` without logging it (for example `DisplayClientDialog.razor:136`), which will hide the failures above.
- **L7.** Architecture: `Application` references `Infrastructure` and the concrete `FidsDbContext`. User management exists twice (`FidsUserService` and the shared handlers) with different rules. `Web\Endpoints\Identities\RoleEndpoints.cs` is never mapped, and its PUT and POST also lack permission checks if it is mapped later.

## What looked sound
No missing constructor dependency was found among the explicitly registered FIDS services (read, not run). Singletons do not capture `FidsDbContext`. The initial migration's tables match the `OnModelCreating` mappings I compared by eye. The airline image endpoint validates path segments. Committed JWT keys in the gateway settings are empty.
