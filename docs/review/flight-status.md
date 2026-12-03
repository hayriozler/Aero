# Flight module re-check (status of docs/review/flight.md), 2026-12-03

Re-checked 2026-12-03 against HEAD c68ec97. Static read only: nothing was built, run or tested, and the two new outbox test classes were read, not executed. I read the changes in `git log 0535272..HEAD` and `git diff 0535272..HEAD -- src/Flight src/Shared tests/Aero.Flight.Tests`, then checked every old finding against the current files. Items that can only be confirmed at runtime are marked [unconfirmed]. Abbreviations: `Api` = `src/Flight/Aero.Flight.Api`, `App` = `src/Flight/Aero.Flight.Application`, `Infra` = `src/Flight/Aero.Flight.Infrastructure`, `Web` = `src/Flight/Aero.Flight.Web`, `Mig` = `src/Flight/Aero.Flight.Migrations`, `Shared` = `src/Shared`, `Tests` = `tests/Aero.Flight.Tests`. The Low items had no IDs in `flight.md`. Here they are numbered L1-L10 in the order they appear there. `DOC` is the `src/Flight/CLAUDE.md` section.

Checked and found OK for tenancy:
- The API sets the tenant before any DbContext is resolved: `Api/Infrastructure/Middleware/TenantResolutionMiddleware.cs:13-24` runs after `UseRouting` and before authentication (`Api/Program.cs:84-87`).
- Every Quartz job resolves its DbContext in a new scope after `ITenantContext.Set` (`App/Scheduling/TenantQuartzRunner.cs:27-29`, `TenantJobRegistrar.cs:51-53`).
- The RabbitMQ consumer does the same (`Infra/Messaging/InboxConsumerService.cs:39-41`).
- Memory-cache keys include the tenant id (`App/Rules/RuleEngine.cs:55`, `App/Metadatas/Handlers/CachedReferenceQueryHandlers.cs:31`).
- A token for tenant A on `/{tenantB}/api/...` is refused with 403 by the group filter (`Api/Infrastructure/TenantAuthorizationExtensions.cs:14-24`, applied to the whole group at `Api/Program.cs:89`).
- Every Flight endpoint group requires authorization, either at group level or per route (all files under `Api/Endpoints`).

## Summary

- FIXED: 13 (C1, C2, C3, C4, H5, H6, H9, M12, L7, DOC, NEW-1, NEW-2, NEW-4)
- CHANGED: 4 (H3, H10, L4, L6)
- STILL OPEN: 27 (H1, H2, H4, H7, H8, M1-M11, M13-M15, L1, L2, L3, L5, L8, L9, L10, NEW-3)
- CANNOT TELL: 0 (H6 is fixed in code, but its PostgreSQL test only runs when `AERO_TEST_POSTGRES` is set, so the result is [unconfirmed] at runtime)
- NEW: 9 (N-1 to N-9)

Top 3 to do:
1. N-1 together with H8. The runtime Flight DbContext lost `UseQuerySplittingBehavior(SplitQuery)`. The flight list (which already loads the whole table) and the delete handlers now run as single cartesian joins.
2. H1 and H7, still open: rule-engine correctness and the inbox.
   - H1: resource-count rules add duplicates on update, because update paths load only `Routings`.
   - H7: an unknown inbox message type stays pending forever and eventually blocks the inbox.
3. N-2 and N-3, both from the tenant-catalog move:
   - N-2: an active tenant without an enabled FLIGHT interface gives a 500 on every API call and an endless requeue loop in the consumer.
   - N-3: the migrations check `tenant.Id == "ayt"` while tenants are now created as `AYT`, so the FIDS client app is never seeded.

---

## Critical

| ID | Status | Category | Evidence |
|---|---|---|---|
| C1 | FIXED | Security | `Api/Endpoints/Identities/UserEndpoints.cs` has 8 routes and 8 `RequireAuthorization(Permissions...)` calls. `RoleEndpoints.cs` has 9 and 9. `Api/Program.cs:66-67` registers the permission policy provider and handler. No endpoint test exists yet (see H10). |
| C2 | FIXED | Bug | `Shared/Aero.Shared.Application/Handlers/RolePermissions/SetRolePermissionsCommandHandler.cs:27-51` checks the codes against the Permission table, then removes and adds only the difference. Returns RoleNotFound or Protected (lines 21-25). |
| C3 | FIXED | Bug | `Web/Program.cs:49` uses `https+http://flight-api`. Runtime resolution is [unconfirmed]. |
| C4 | FIXED | Bug | The default is `J`: `src/Flight/Aero.Flight.Domain/Ops/OpsFlight.cs:14` and `Metadatas/FlightTypeCodes.cs:6`. A blank type keeps the current one (`OpsFlight.cs:123-128`). Tests are in `Tests/FlightTypeDefaultTests.cs`. Two parts are still open: the seasonal job has no per-candidate isolation (`App/Scheduling/SeasonalFlightScheduleProcessorJob.cs:54-69`, `86-101`), so the first failure ends the run; and an unknown type code fails the FK and returns 500 (see M5). |

## High

| ID | Status | Category | Evidence |
|---|---|---|---|
| H1 | STILL OPEN | Bug | `App/OpsFlights/Commands/FlightUpdateService.cs:31,67` still loads only `Routings`. `App/Rules/FlightRuleFieldCatalog.cs:156-157,160-164` compares against `OpsCounters/OpsBelts/OpsGates.Count`. The comment at lines 52-54 says this is idempotent, which holds only when the collections are loaded. |
| H2 | STILL OPEN | Bug | `Web/Services/Identity/AdminModels.cs:3` `RoleDto(int Id, ...)`. `Web/Services/ApiClient.cs:49-71` still sends an `int roleId`. `Web/Pages/Admin/EditUserRolesDialog.razor:57,62` passes `role.Id`. |
| H3 | CHANGED (no change since 12-02) | Bug | `Shared/Aero.Shared.Infrastructure/Services/JwtTokenService.cs:17` uses `ExpiryMinutes`. Web still rejects the cookie when the API token expires and has no refresh (`Web/Program.cs:34-45`). |
| H4 | STILL OPEN | Bug | `src/Aspire/Aero.ServiceDefaults/Extensions.cs:31` calls `AddStandardResilienceHandler()` without `DisableForUnsafeHttpMethods()`. |
| H5 | FIXED | Bug | `Infra/Persistence/Interceptors/FlightOutboxInterceptor.cs:68-75` handles a `Deleted` flight. Lines 118-126 map it to `flight.{arrival,departure}.deleted` (`src/Flight/Aero.Flight.Contracts/Topology/RoutingKeys.cs:12-13`). FIDS handles these keys (`src/Fids/Aero.Fids.Web/BackgroundServices/FlightUpdatesConsumer.cs:73`). Tests: `Tests/FlightOutboxInterceptorTests.cs:113-165`. |
| H6 | FIXED [unconfirmed at runtime] | Bug | Before the payload is built, `FlightOutboxInterceptor.cs:53,145-153` asks `SequenceKeyAllocator` (`Infra/Persistence/Interceptors/SequenceKeyAllocator.cs:15-36`) for real sequence values. In-memory tests (`Tests/FlightOutboxInterceptorTests.cs:47-89`) cover the id, the child FlightId, and several new flights in one save. The PostgreSQL test (`Tests/FlightOutboxPostgresTests.cs:38-66`) is skipped unless `AERO_TEST_POSTGRES` is set (lines 15-19). |
| H7 | STILL OPEN | Bug | `App/Scheduling/InboxProcessorJob.cs:45-46` still does `continue` on an unknown message type, so the row stays pending and is claimed again on every run. |
| H8 | STILL OPEN, now worse | Performance | `App/OpsFlights/Queries/GetFlightsQueryHandler.cs:57-62` materializes every match and pages in memory (lines 80-88). `App/Resources/GetGanttItemsQueryHandler.cs:32-62` loads everything with `ToListAsync` and filters the range afterwards (line 91). The only flight index is still `(AirlineCode, FlightNumber, FlightDate)` (`ArrivalFlightConfiguration.cs:30`). Since split query was removed (N-1), the three collection projections per flight (lines 23-26, 32-35) are joined in one query. |
| H9 | FIXED | Security | `Api/appsettings.json` has no `Jwt:Key`. `Api/Program.cs:50` throws if it is missing. The AppHost passes `flight-jwt-key` (`src/Aspire/Aero.AppHost/AppHost.cs:13,68`). The old key is still in git history, so rotate it. |
| H10 | CHANGED | Maintainability | `Tests` now has 5 test classes: validators, flight type default, outbox interceptor (5 in-memory tests), outbox on PostgreSQL (1, opt-in), and OpsFlight. There are still no authorization-matrix, handler, inbox or Web-contract tests. |

## Medium

| ID | Status | Category | Evidence |
|---|---|---|---|
| M1 | STILL OPEN | Bug | `App/OpsFlights/Resources/FlightResourceService.cs:47-48` passes both values, and `src/Flight/Aero.Flight.Domain/Ops/Resources/ResourceBase.cs:22-32` overwrites both, so a missing begin or end becomes null. |
| M2 | STILL OPEN | Bug | `App/OpsFlights/InboundProcessors/FlightInboundProcessor.cs:82-84` looks a resource up by `r.Id == resourceId` without checking `FlightId`. |
| M3 | STILL OPEN | Bug | `App/OpsFlights/Commands/UpdateFlightSteps.cs:63` `UpdateAircraft(..., null)` and `:65` `UpdateParkPosition(f.ParkPositionCode)`. |
| M4 | STILL OPEN | Bug | `App/OpsFlights/Validators/ArrivalCreateRequestValidator.cs:16-20` allows FlightTypeCode 10, CallSign 20, AircraftCode 20, AircraftTypeCode 10. The columns are 1, 8, 10 and 5 (`Infra/Persistence/Configurations/Flights/FlightConfiguration.cs:19-26`). |
| M5 | STILL OPEN | Best practice | `Api/Program.cs:81-87`: only `RuleValidationExceptionMiddleware`, with no `IExceptionHandler` or ProblemDetails. This also covers the unknown flight type FK error from C4 and the missing tenant setting from N-2. |
| M6 | STILL OPEN | Bug | `Shared/Aero.Shared.Application/Handlers/Audits/AuditQueryHandler.cs:16` `int.Parse(query.Id)` throws for a role name. |
| M7 | STILL OPEN | Bug | `App/OpsFlights/Routings/RoutingCommands.cs:52-53,70-71,94-95` saves, then calls `RefreshAsync`. |
| M8 | STILL OPEN | Bug | `App/OpsFlights/Commands/FlightCreationService.cs:44,84` use `input.Sta.Date`/`Std.Date`. `FlightInboundProcessor.cs:35,46` use `UtcDateTime.Date`. |
| M9 | STILL OPEN | Bug | There is no concurrency token in Flight or Shared code (a grep for `IsConcurrencyToken`, `IsRowVersion` and `xmin` finds nothing outside migrations). |
| M10 | STILL OPEN | Bug | `Shared/Aero.Shared.Infrastructure/Interceptors/AuditInterceptor.cs:89` does a second `SaveChangesAsync(CancellationToken.None)` in `SavedChangesAsync`. |
| M11 | STILL OPEN | Bug | `Infra/Messaging/RabbitMqMessageBus.cs:39` `requeue: true`, `:73` `mandatory: false`. Channels at `:12,18,49` have no confirms and no QoS. N-2 adds a new way to hit the requeue loop. |
| M12 | FIXED | Maintainability | `App` references no Infrastructure, and `Infra/DependencyInjection.cs:48-49` maps the interfaces. Unchanged since 12-02. |
| M13 | STILL OPEN | Maintainability | `Web/Services/Identity/AdminModels.cs` and `Web/Services/Flights/FlightModels.cs` are still hand-written copies of the API contracts. |
| M14 | STILL OPEN | Bug | `Web/Services/ApiClientBase.cs:19,23` reads the tenant and token from `httpContextAccessor.HttpContext`. |
| M15 | STILL OPEN | Bug | `App/OpsFlights/Queries/GetArrivalFlightDetailQueryHandler.cs:14` and `GetDepartureFlightDetailQueryHandler.cs:14` include only `Routings`. |

## Low

| ID | Item | Status | Category | Evidence |
|---|---|---|---|---|
| L1 | Open redirect `/\host` | STILL OPEN | Security | `Web/Endpoints/Auth/AuthEndpoints.cs:36` `['/', not '/', ..]` still accepts `/\`. |
| L2 | SVG upload | STILL OPEN | Security | `App/Metadatas/ImageUploadValidation.cs:9` still allows `image/svg+xml`. |
| L3 | Login ignores `ExpirationDate` | STILL OPEN | Security | `Shared/Aero.Shared.Application/Handlers/Logins/LoginCommandHandler.cs:20` checks only `IsActive`, and `RefreshTokenCommandHandler.cs:21` is the same. There is no lockout. |
| L4 | `Location` header | CHANGED (no change since 12-02) | Bug | `Api/Endpoints/Flights/FlightResourceEndpoints.cs:99` uses `$"{basePath}/{result.Id}"`, where `basePath` is the route template (line 75). It has no tenant prefix. |
| L5 | `Expression.Constant(id)` | STILL OPEN | Performance | `App/Metadatas/Handlers/MetadataGetQueryHandler.cs:26`. |
| L6 | Stale `AeroFlight.Migrations` name | CHANGED | Maintainability | The tenant catalog now uses `Aero.Tenant.Migrations` (`Shared/Aero.Shared.WebUtilities/DependencyInjections/TenantCatalogServiceCollectionExtensions.cs:26`). The old name remains in `Infra/Persistence/AeroFlightDbContextFactory.cs:13`, which nothing references (dead code, delete it), and in `src/Fids/Aero.Fids.Infrastructure/Persistence/FidsDbContextFactory.cs:11`. |
| L7 | `FrameworkMetadata` / `ProjectMetadata`, Domain `InternalsVisibleTo` | FIXED | Maintainability | `Infra/Aero.Flight.Infrastructure.csproj:1-20` has only PackageReference and ProjectReference. The Domain csproj no longer has `InternalsVisibleTo`. |
| L8 | Misleading sequence names | STILL OPEN (verified) | Maintainability | `ArrivalFlightConfiguration.cs:28` asks for `ArrivalFlightSequence`, but the shared base property keeps the last setting. The new InitialCreate creates no such sequence (`Mig/Migrations/20261203113710_InitialCreate.cs:30-43`), and `ArrivalFlight` uses `DepartureFlightSequence` (line 2061, table at 2057). `ArrivalRouting` uses `DepartureRoutingSequence` (line 2446). Ids stay unique, and `SequenceKeyAllocator` reads the same metadata, so it stays consistent. |
| L9 | `FlightCreatorJob` seeded enabled | STILL OPEN | Bug | `Mig/Seeders/JobScheduleSeeder.cs:12` seeds it for every tenant, and `TenantJobRegistrar` schedules every enabled row. |
| L10 | `PostgresRetryStrategy` not on Flight | STILL OPEN | Best practice | It is used in Scanner and TextMessageParser, but not in `Infra/DependencyInjection.cs:32-46`. |

## Docs and earlier NEW items

| ID | Status | Category | Evidence |
|---|---|---|---|
| DOC | FIXED | Docs | `src/Flight/CLAUDE.md` was rewritten in 7268067. It now says .NET 11, uses `Aero.Flight.*` names, describes the outbox/inbox, the `J` default and `flight-jwt-key`, and no longer mentions FluentAssertions or `IEventDispatcher`. See N-7 for what is still stale around it. |
| NEW-1 | FIXED | Security | It depended on C2, which is fixed. |
| NEW-2 | FIXED | Security | `src/Aspire/Aero.AppHost/AppHost.cs:13,68` passes `Jwt__Key` from `flight-jwt-key`. |
| NEW-3 | STILL OPEN | Security | `Shared/Aero.Shared.Application/Handlers/Logins/LoginSession.cs:28-32` still merges provider claims with no reserved-name filter. Flight registers no provider, so Flight is not exposed today. |
| NEW-4 | FIXED | Maintainability | The dead `ProjectMetadata` items are gone from the Infrastructure csproj (see L7). |

---

## New findings

### N-1 (Medium, Performance). The runtime Flight context no longer uses split queries
- **Evidence:** in the diff, `Infra/DependencyInjection.cs:39` changed from `UseNpgsql(..., npgsql => npgsql.MigrationsAssembly(...).UseQuerySplittingBehavior(SplitQuery))` to a plain `UseNpgsql(connectionString)`. Only the migrations runner still sets split query (`Mig/FlightMigrationsConfiguration.cs:16-19`). No query in Flight calls `AsSplitQuery()`.
- **Affected queries,** which now run as one SQL statement with a row for every combination of child rows:
  - The delete handlers include 7-8 collections each (`App/OpsFlights/Handlers/DeleteArrivalFlightCommandHandler.cs:16-24,32-41`, `DeleteDepartureFlightCommandHandler.cs:16-24,33-40`).
  - The flight list projects gates, belts or counters, and park positions per row over the whole result (`GetFlightsQueryHandler.cs:19-35`, compounding H8).
  - The rule load includes three collections plus a `ThenInclude` (`App/Rules/RuleEngine.cs:64-72`; cached per tenant, so less hot).
- **Runtime:** EF also logs a multiple-collection-include warning [unconfirmed].
- **Fix:** restore `.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)`. Better, put one `UseFlightNpgsql` extension in Infrastructure that both the API and the migrations runner call, so the two cannot drift again. Dropping `MigrationsAssembly` from the runtime context is harmless, because the API never migrates.

### N-2 (Medium, Bug). An active tenant without an enabled FLIGHT connection setting breaks the API and loops the consumer
- **Where the setting comes from:** the connection string is now a catalog setting. `Shared/Aero.Shared.Infrastructure/Tenancy/TenantStore.cs:59-66` keeps only the settings of enabled interfaces, and `Infra/DependencyInjection.cs:37-38` calls `GetRequiredSettingValue`, which throws `InvalidOperationException` when the setting is missing (`Shared/Aero.Shared.Application/Tenancy/TenantContextExtensions.cs:9-10`).
- **API:** `TenantResolutionMiddleware.cs:14` checks only `IsActive`, so such a tenant passes. Every request that touches the database, login included, then returns 500 (no exception mapping, M5).
- **Consumer:**
  1. `InboxConsumerService.cs:41` throws.
  2. `RabbitMqMessageBus.cs:36-39` nacks with `requeue: true`.
  3. The message comes back at once, forever.
- **Quartz:** jobs only log a warning per tenant (`TenantJobRegistrar.cs:37-40`).
- **Why this is new:** before the move every tenant row carried a connection string, so this case could not happen. A FIDS-only or Scanner-only tenant now triggers it.
- **Fix:** treat a tenant without `FLIGHT.ConnectionString` as "not served here". Return 404 in the middleware, and return `false` (no requeue) in the consumer. Fixing M11 (no blind requeue) covers the consumer side as well.

### N-3 (Medium, Bug). The FIDS client app is no longer seeded, because the tenant id is now upper case
- **Evidence:**
  - `Mig/Program.cs:93` runs `ClientAppSeeder` only when `tenant.Id == "ayt"` (case-sensitive).
  - The tenant migrations now create the tenants as `"AYT"` and `"SAW"` (`src/Tenancy/Aero.Tenant.Migrations/Program.cs:43-44`, `Tenant.Create` keeps the id as given in `Shared/Aero.Shared.Domain/Tenancy/Tenant.cs:13-21`).
  - Without the client app, FIDS logs "No 'Aero.Fids' ClientApp provisioned" and starts with an empty board (`src/Fids/Aero.Fids.Application/Flights/FlightBoardBootstrapper.cs:160`).
- **Runtime:** [unconfirmed]. It depends on catalog contents: a catalog that still has an `ayt` row from before the reset would hide the problem.
- **Fix:** do not hard-code a tenant here. Seed the client app for every tenant that has the FIDS interface. Failing that, compare with `StringComparison.OrdinalIgnoreCase`.

### N-4 (Low, Best practice). `!` suppression and a side-effecting setting read in the flight list
- **The `!`:** `GetFlightsQueryHandler.cs:83` reads `FLIGHT.HomeAirport` with `(await ...GetSettingValueAsync(...))!`. The setting can be missing: the catalog stores it as an optional row, and `TenantStore.cs:68-70` already falls back to `""` for `TenantInfo.HomeAirport`. A missing setting therefore sends null into the non-nullable origin/destination fields of `MergedFlightRow` (line 139). This breaks the "no `!` without an invariant" rule in `src/Flight/CLAUDE.md`.
- **The side effect:** `Shared/Aero.Shared.Application/Tenancy/TenantContext.cs:13-21` re-reads the tenant from the store and overwrites `_tenant` in the middle of a request. If the tenant was removed from the catalog in between, `IsResolved` turns false.
- **Fix:** `TenantInfo` already carries the decrypted settings, so use the synchronous `GetRequiredSettingValue` (or `TenantInfo.HomeAirport`) and drop the `!`. Make `GetSettingValueAsync` pure, or remove it.

### N-5 (Low, Maintainability). `TenantInterfaceSettingConst` namespace does not match its folder
- **Evidence:** `Shared/Aero.Shared.Contracts/Tenancy/TenantInterfaceSettingConst.cs:1` declares `namespace Aero.Shared.Domain` inside the Contracts project. The root `CLAUDE.md` naming rule requires folders, projects and namespaces to match. It is the reason Flight files now import `Aero.Shared.Domain` for a Contracts type (`Infra/DependencyInjection.cs:9`, `GetFlightsQueryHandler.cs:6`, `Mig/Program.cs:10`).
- **Fix:** change it to `Aero.Shared.Contracts.Tenancy`.

### N-6 (Low, Best practice). The new tenant log scope misses the error logs that most need it
- **API:** `TenantResolutionMiddleware.cs:23-25` opens the scope around `next`. An unhandled endpoint exception unwinds out of the scope before the hosting layer logs it, so the 500 log has no tenant [unconfirmed].
- **Consumer:** `InboxConsumerService.cs:38` opens the scope inside `PersistAsync`, but failures are logged by `RabbitMqMessageBus.cs:38`, outside it.
- **Fix:** add an exception handler inside the tenant scope (this pairs with M5), and log the consumer failure inside `PersistAsync` or pass the tenant to the bus log. Another option is to tag the current `Activity` with the tenant id, which survives the unwinding.

### N-7 (Low, Docs). Stale pointers around the rewritten Flight guide
- **Root `CLAUDE.md`:** lines 40-42 still say `src/Flight/CLAUDE.md` holds "older guidance written for a previous layout". That is no longer true after 7268067.
- **`src/Flight/.claude/agents/web-frontend.md`:** it is tracked in git, and lines 3-41 still use `AeroFlight.*` project paths, the `api` resource name and `src/AeroFlight.Web`. The skills under `src/Flight/.claude/skills/` were not read in detail.
- **Fix:** update the root note to cover only `.claude/`, then refresh or delete those files.

### N-8 (Low, Maintainability). Comment blocks against the module's own convention
- **Rule:** `src/Flight/CLAUDE.md` says "No comment blocks", one short line at most.
- **Multi-line comments still present in Flight code:**
  - `App/Scheduling/InboxProcessorJob.cs:48-54` and `68-73`
  - `App/Scheduling/TenantJobRegistrar.cs:65-66`
  - `App/Rules/FlightRuleFieldCatalog.cs:52-54` and `145-154`. The first of these is also misleading: see H1.
  - `App/Rules/RuleEngine.cs:43-48`
  - `GetFlightsQueryHandler.cs:93-94` and `128-130`
- These blocks are older than this round, but the guide was rewritten in this round and they now contradict it.
- **Fix:** shorten each to one line, or move the reasoning into names or the commit message. In H1's case, fix the claim itself.

### N-9 (Info, Bug). Tenants added after startup get no scheduled jobs
- **Evidence:** jobs are registered only in `TenantJobRegistrar.StartAsync` (`App/Scheduling/TenantJobRegistrar.cs:26-44`). Nothing reacts to `ITenantStore.Invalidate()` or to a new catalog row. A tenant added through the tenant migrations while `flight-api` is running therefore has no outbox dispatch, no inbox processing and no seasonal generation until the API restarts. Its outbox rows pile up.
- **Why only Info:** this is not a regression. With the catalog now provisioned by a separate process, though, it is easier to hit.
- **Fix:** add a periodic reconcile job, or register jobs lazily per tenant.
