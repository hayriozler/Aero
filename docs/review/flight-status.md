# Flight module re-check, 2026-12-03 (fourth run)

Re-checked 2026-12-03 against HEAD c189252 plus the uncommitted changes in the working tree. Static read only: nothing was built, run or tested. I read `git log c68ec97..HEAD` (6 commits) and `git diff -w c68ec97 -- src/Flight src/Shared tests/Aero.Flight.Tests`. Most of that diff is `using` ordering, `_camelCase` field renames and other style fixes. The content changes are:
- `Flight.Application` now references `Microsoft.EntityFrameworkCore.Relational`.
- Npgsql OpenTelemetry tracing, with the tenant catalog opted out.
- The FIDS client app is now seeded by the tenant migrations, and the Flight migrations no longer seed it.
- Client app secrets are now PBKDF2 hashes, checked by `ClientAppManager` (uncommitted).

I then checked every earlier finding against the current files. Items that can only be confirmed at runtime are marked [unconfirmed].

Abbreviations:
- `Api` = `src/Flight/Aero.Flight.Api`
- `App` = `src/Flight/Aero.Flight.Application`
- `Infra` = `src/Flight/Aero.Flight.Infrastructure`
- `Web` = `src/Flight/Aero.Flight.Web`
- `Mig` = `src/Flight/Aero.Flight.Migrations`
- `Shared` = `src/Shared`
- `TenantMig` = `src/Tenancy/Aero.Tenant.Migrations`
- `Tests` = `tests/Aero.Flight.Tests`

L1-L10 are the unnamed Low items of the original 2026-11-30 report, in its order. `DOC` is the `src/Flight/CLAUDE.md` section.

Checked and found OK for tenancy (unchanged since the last run):
- The API sets the tenant before any DbContext is resolved: `Api/Infrastructure/Middleware/TenantResolutionMiddleware.cs:110-125` runs after `UseRouting` and before authentication (`Api/Program.cs:84-87`).
- Each Quartz job looks up its tenant and resolves the DbContext in a new scope after `ITenantContext.Set` (`App/Scheduling/TenantQuartzRunner.cs:16-29`, `TenantJobRegistrar.cs:51-53`).
- The RabbitMQ consumer does the same (`Infra/Messaging/InboxConsumerService.cs:31-41`).
- A token for tenant A on `/{tenantB}/api/...` gets a 403 from the group filter (`Api/Infrastructure/TenantAuthorizationExtensions.cs:144-154`, applied to the whole group at `Api/Program.cs:89`).
- The client-token endpoint (`Api/Program.cs:91`) looks up the client app by the route tenant (`Shared/Aero.Shared.Infrastructure/Tenancy/ClientAppManager.cs:15-16`). It checks the begin and end dates (line 21) and the PBKDF2 hash (line 24). The token it issues carries that tenant (`Shared/Aero.Shared.Application/Handlers/Logins/ClientTokenCommandHandler.cs:22,38`), so it cannot be used on another tenant's routes. Only `Aero.Fids` gets a role (`ClientAppRoles.cs:62-65`), and that role has flight read access only (`Mig/Seeders/IdentitySeeder.cs:26`). Old rows that still hold an encrypted secret fail `Verify` without an exception (`Shared/Aero.Shared.Infrastructure/Services/PasswordHasherService.cs:22-35`), and the tenant migrations then replace them with a hash (`TenantMig/Seeder/ClientAppSeeder.cs:27-32`).

## Summary

- FIXED: 14 (C1, C2, C3, C4, H5, H6, H9, M12, L7, DOC, NEW-1, NEW-2, NEW-4, N-3)
- CHANGED: 4 (H3, H10, L4, L6)
- STILL OPEN: 35 (H1, H2, H4, H7, H8, M1-M11, M13-M15, L1, L2, L3, L5, L8, L9, L10, NEW-3, N-1, N-2, N-4 to N-9)
- CANNOT TELL: 0 (H6 is fixed in code. Its PostgreSQL test runs only when `AERO_TEST_POSTGRES` is set, so the runtime result is [unconfirmed].)
- NEW: 6 (N-10 to N-15)

Top 3 to do:
1. H1 and H7, the two open High bugs:
   - H1: resource-count rules add duplicates on every update, because update paths load only `Routings`.
   - H7: an inbox message with an unknown type stays pending forever and is claimed again on every run.
2. N-1 together with H8. The runtime DbContext still has no split query. `UseFlightNpgsql` exists, but only the migrations project uses it. The flight list loads every match and pages in memory.
3. N-2 and N-10, tenant robustness:
   - N-2: a tenant without an enabled FLIGHT setting gets a 500 on every call, and its RabbitMQ messages are requeued in an endless loop.
   - N-10: one tenant whose Flight database fails to migrate stops the Flight migrations for every tenant. Because of `WaitForCompletion`, `flight-api` and `fids-migrations` then never start.

---

## Critical

| ID | Status | Category | Evidence |
|---|---|---|---|
| C1 | FIXED | Security | Every route in `Api/Endpoints/Identities/UserEndpoints.cs` (lines 21-111) and `RoleEndpoints.cs` (lines 21-119) has `RequireAuthorization(Permissions...)`. `Api/Program.cs:66-67` registers the policy provider and handler. There is still no endpoint test (see H10). |
| C2 | FIXED | Bug | `Shared/Aero.Shared.Application/Handlers/RolePermissions/SetRolePermissionsCommandHandler.cs:27-38` checks the codes against the Permission table, and lines 41-51 remove and add only the difference. The only change this round is the `FixedRole` namespace (line 3). |
| C3 | FIXED | Bug | `Web/Program.cs` still uses `https+http://flight-api`. Not changed this round. Runtime resolution is [unconfirmed]. |
| C4 | FIXED | Bug | The default type is `J` (`src/Flight/Aero.Flight.Domain/Ops/OpsFlight.cs:14`), and `Tests/FlightTypeDefaultTests.cs` covers it. Still open around it: the seasonal job has no per-candidate error handling (`App/Scheduling/SeasonalFlightScheduleProcessorJob.cs:54-69,86-101`), so the first failure ends the run. An unknown type code still becomes a 500 (M5). |

## High

| ID | Status | Category | Evidence |
|---|---|---|---|
| H1 | STILL OPEN | Bug | `App/OpsFlights/Commands/FlightUpdateService.cs:30,66` include only `Routings`. `App/Rules/FlightRuleFieldCatalog.cs:155-156,167-171` count the not-loaded `OpsCounters`/`OpsGates`/`OpsBelts`. The comments at lines 51-53 and 150-151 claim the actions are idempotent, which is true only when those collections are loaded. |
| H2 | STILL OPEN | Bug | `Web/Services/Identity/AdminModels.cs:3` `RoleDto(int Id, ...)`. `Web/Services/ApiClient.cs:49-71` sends an `int roleId`. The API routes use role names (`RoleEndpoints.cs:34,79,87`, `UserEndpoints.cs:79`). `Web/Pages/Admin/EditUserRolesDialog.razor:57,62` passes `role.Id`. |
| H3 | CHANGED (no change since 12-02) | Bug | `Shared/Aero.Shared.Infrastructure/Services/JwtTokenService.cs:17` uses `ExpiryMinutes`. The Web cookie lives 8 hours and is signed out when the API token expires, with no refresh (`Web/Program.cs:31-42`). |
| H4 | STILL OPEN | Bug | `src/Aspire/Aero.ServiceDefaults/Extensions.cs:32` calls `AddStandardResilienceHandler()` without `DisableForUnsafeHttpMethods()`, so POST/PUT/DELETE calls from Web to the API are retried. |
| H5 | FIXED | Bug | `Infra/Persistence/Interceptors/FlightOutboxInterceptor.cs:68-75` handles a deleted flight and publishes the `deleted` routing keys. Tests: `Tests/FlightOutboxInterceptorTests.cs`. |
| H6 | FIXED [unconfirmed at runtime] | Bug | `Infra/Persistence/Interceptors/SequenceKeyAllocator.cs:11-37` assigns sequence values before the payload is built. The in-memory tests pass (per REVIEW-REPORT). `Tests/FlightOutboxPostgresTests.cs` is skipped unless `AERO_TEST_POSTGRES` is set. |
| H7 | STILL OPEN | Bug | `App/Scheduling/InboxProcessorJob.cs:45-46` does `continue` on an unknown message type without marking the row, so it stays pending. The claim query takes the oldest pending ids first (`TenantQuartzRunner.cs:47-48`), so 20 such rows block the inbox completely. |
| H8 | STILL OPEN | Performance | `App/OpsFlights/Queries/GetFlightsQueryHandler.cs:58,61` materialize every match, and lines 85-86 page in memory. `App/Resources/GetGanttItemsQueryHandler.cs:32-79` loads everything and filters the date range in memory at line 91. The only flight index is `(AirlineCode, FlightNumber, FlightDate)` (`ArrivalFlightConfiguration.cs:30`, `DepartureFlightConfiguration.cs:30`). With N-1 still open, the collection projections at `GetFlightsQueryHandler.cs:23-26,32-35` run as one joined query. |
| H9 | FIXED | Security | `Api/Program.cs:50` throws if `Jwt:Key` is missing. The AppHost passes `flight-jwt-key` (`src/Aspire/Aero.AppHost/AppHost.cs:13,76`). The old key is still in git history, so rotate it. |
| H10 | CHANGED (no change since last run) | Maintainability | `Tests` still has 5 test classes: validators, flight type default, outbox interceptor, PostgreSQL outbox (opt-in) and OpsFlight. The diff renamed only `Time` to `_time`. Still missing: authorization-matrix, handler, inbox and Web-contract tests. The new `ClientAppManager` date and hash check has no test anywhere; `tests/Aero.Fids.Tests/ClientTokenTests.cs:71-75` replaces it with a fake. |

## Medium

| ID | Status | Category | Evidence |
|---|---|---|---|
| M1 | STILL OPEN | Bug | `App/OpsFlights/Resources/FlightResourceService.cs:47-48` calls `SetPlan`/`RecordActual` when either value is set. `src/Flight/Aero.Flight.Domain/Ops/Resources/ResourceBase.cs:22-32` overwrites both, so the missing one becomes null. |
| M2 | STILL OPEN | Bug | `App/OpsFlights/InboundProcessors/FlightInboundProcessor.cs:82-84` finds a resource by `r.Id == resourceId` only. It does not check that the resource belongs to the message's flight. |
| M3 | STILL OPEN | Bug | `App/OpsFlights/Commands/UpdateFlightSteps.cs:62` passes `null` as the last argument of `UpdateAircraft`, and line 64 calls `UpdateParkPosition(f.ParkPositionCode)`. |
| M4 | STILL OPEN | Bug | `App/OpsFlights/Validators/ArrivalCreateRequestValidator.cs:15-19` allows FlightTypeCode 10, CallSign 20, AircraftCode 20 and AircraftTypeCode 10 characters. The columns are 1, 8, 10 and 5 (`Infra/Persistence/Configurations/Flights/FlightConfiguration.cs:19-26`). |
| M5 | STILL OPEN | Best practice | `Api/Program.cs:81-87` adds only `RuleValidationExceptionMiddleware`. The shared `ExceptionHandlingMiddleware` (`Shared/Aero.Shared.WebUtilities/Middlewares/ExceptionHandlingMiddleware.cs:8-37`, which writes ProblemDetails) is used by Scanner (`Program.cs:105`) and TextMessageParser (`Program.cs:67`), but not by Flight. |
| M6 | STILL OPEN | Bug | `Shared/Aero.Shared.Application/Handlers/Audits/AuditQueryHandler.cs:16` does `int.Parse(query.Id)`, which throws for a role name. |
| M7 | STILL OPEN | Bug | `App/OpsFlights/Routings/RoutingCommands.cs:52-53,70-71,94-95` save, then call `RefreshAsync`, so the country type is written in a second save. |
| M8 | STILL OPEN | Bug | `App/OpsFlights/Commands/FlightCreationService.cs:44,84` take the flight date from the local `input.Sta.Date`/`Std.Date`. `FlightInboundProcessor.cs:35,46` use `UtcDateTime.Date`. The two paths give different dates for flights near midnight. |
| M9 | STILL OPEN | Bug | No concurrency token in Flight or Shared code. A grep for `IsConcurrencyToken`, `IsRowVersion`, `xmin` and `ConcurrencyCheck` outside migrations finds nothing. |
| M10 | STILL OPEN | Bug | `Shared/Aero.Shared.Infrastructure/Interceptors/AuditInterceptor.cs:89` calls `SaveChangesAsync(CancellationToken.None)` a second time inside `SavedChangesAsync` (line 72). |
| M11 | STILL OPEN | Bug | `Infra/Messaging/RabbitMqMessageBus.cs:39` nacks with `requeue: true` on any exception, and `:73` publishes with `mandatory: false`. The channels at `:12,19,49` have no publisher confirms and no QoS. |
| M12 | FIXED | Maintainability | `App/Aero.Flight.Application.csproj:13-17` references no Infrastructure project. Its EF packages are now `Microsoft.EntityFrameworkCore` and `.Relational` (lines 5-7), with no Npgsql. |
| M13 | STILL OPEN | Maintainability | `Web/Services/Identity/AdminModels.cs` and `Web/Services/Flights/FlightModels.cs` are still hand-written copies of the API contracts. H2 is a result of this. |
| M14 | STILL OPEN | Bug | `Web/Services/ApiClientBase.cs:18,22` read the tenant and token from `httpContextAccessor.HttpContext`. In Blazor Server, this is null after the first render. |
| M15 | STILL OPEN | Bug | `App/OpsFlights/Queries/GetArrivalFlightDetailQueryHandler.cs:14` and `GetDepartureFlightDetailQueryHandler.cs:14` include only `Routings`. |

## Low

| ID | Item | Status | Category | Evidence |
|---|---|---|---|---|
| L1 | Open redirect `/\host` | STILL OPEN | Security | `Web/Endpoints/Auth/AuthEndpoints.cs:36` checks `['/', not '/', ..]`, which still accepts `/\`. |
| L2 | SVG upload | STILL OPEN | Security | `App/Metadatas/ImageUploadValidation.cs:9` still allows `image/svg+xml`. |
| L3 | Login ignores `ExpirationDate` | STILL OPEN | Security | `Shared/Aero.Shared.Application/Handlers/Logins/LoginCommandHandler.cs:20` checks only `IsActive`, and so does `RefreshTokenCommandHandler.cs:21`. There is no lockout. |
| L4 | `Location` header | CHANGED (no change since 12-02) | Bug | `Api/Endpoints/Flights/FlightResourceEndpoints.cs:99` builds `$"{basePath}/{result.Id}"` from the route template (line 75), so the header has no tenant prefix. |
| L5 | `Expression.Constant(id)` | STILL OPEN | Performance | `App/Metadatas/Handlers/MetadataGetQueryHandler.cs:26`. A constant makes EF compile a new query plan per id. |
| L6 | Stale `AeroFlight.Migrations` name | CHANGED (no change since last run) | Maintainability | `Infra/Persistence/AeroFlightDbContextFactory.cs:14` still uses `MigrationsAssembly("AeroFlight.Migrations")`, and nothing references it. `Infra/Persistence/AeroFlightConnectionStrings.cs:8` is also unreferenced, and it builds `{tenantId}_aodb` while the real database is `{tenantId}_AERO_FLIGHT` (`TenantMig/Program.cs:69,75`). Delete both. FIDS has the same stale name: `src/Fids/Aero.Fids.Infrastructure/Persistence/FidsDbContextFactory.cs:11`. |
| L7 | `FrameworkMetadata` / Domain `InternalsVisibleTo` | FIXED | Maintainability | Unchanged since the last run. |
| L8 | Misleading sequence names | STILL OPEN | Maintainability | `Infra/.../ArrivalFlightConfiguration.cs:28` asks for `ArrivalFlightSequence`, but the migration creates only `DepartureFlightSequence` (`Mig/Migrations/20261203113710_InitialCreate.cs:31`) and uses it for the arrival tables (lines 2061, 2167). Arrival routings use `DepartureRoutingSequence` (line 2446). The ids are still unique. |
| L9 | `FlightCreatorJob` seeded enabled | STILL OPEN | Bug | `Mig/Seeders/JobScheduleSeeder.cs:12` seeds it for every tenant, and `JobSchedule.IsEnabled` defaults to true (`src/Flight/Aero.Flight.Domain/Scheduling/JobSchedule.cs:10`). `TenantJobRegistrar.cs:55` schedules every enabled row. |
| L10 | `PostgresRetryStrategy` not on Flight | STILL OPEN | Best practice | Scanner (`Program.cs:40`) and TextMessageParser (`Infrastructure/DependencyInjection.cs:26`) use it. `Infra/DependencyInjection.cs:39` uses a plain `UseNpgsql(connectionString)`. |

## Docs and earlier NEW items

| ID | Status | Category | Evidence |
|---|---|---|---|
| DOC | FIXED | Docs | `src/Flight/CLAUDE.md` matches the current layout. N-7 lists what is still stale around it. |
| NEW-1 | FIXED | Security | It depended on C2, which is fixed. |
| NEW-2 | FIXED | Security | `src/Aspire/Aero.AppHost/AppHost.cs:13,76` passes `Jwt__Key`. |
| NEW-3 | STILL OPEN | Security | `Shared/Aero.Shared.Application/Handlers/Logins/LoginSession.cs:27-32` merges provider claims into the token with no filter for reserved names. Flight registers no provider, so Flight is not exposed today. |
| NEW-4 | FIXED | Maintainability | See L7. |

## Previous run's N- items

| ID | Status | Category | Evidence |
|---|---|---|---|
| N-1 | STILL OPEN | Performance | `Infra/DependencyInjection.cs:39` is still `options.UseNpgsql(connectionString)` with no split query. `Mig/FlightMigrationsConfiguration.cs:16-19` has a `UseFlightNpgsql` that sets `SplitQuery`, but only `Mig/Program.cs:34` calls it. The delete handlers include 7-8 collections each (`App/OpsFlights/Handlers/DeleteArrivalFlightCommandHandler.cs:17-23,33-40`). The rule load includes three collections and a `ThenInclude` (`App/Rules/RuleEngine.cs:65-72`). |
| N-2 | STILL OPEN | Bug | `TenantResolutionMiddleware.cs:114` checks only `IsActive`, and `Infra/DependencyInjection.cs:37-38` calls `GetRequiredSettingValue`, which throws. In the consumer, `InboxConsumerService.cs:41` throws, and `RabbitMqMessageBus.cs:36-39` requeues the message forever. |
| N-3 | FIXED | Bug | The Flight migrations no longer seed client apps (`Mig/Program.cs:48-56,91-99`, and `Mig/Seeders/` has no `ClientAppSeeder`). `TenantMig/Program.cs:53-62` seeds `Aero.Fids` for both AYT and SAW from `ClientApps:Fids:Secret`, which the AppHost passes (`AppHost.cs:16,35`). FIDS reads the same secret (`AppHost.cs:93`). Not run [unconfirmed]. |
| N-4 | STILL OPEN | Best practice | `GetFlightsQueryHandler.cs:83` still uses `(await ...GetSettingValueAsync(...))!`. `Shared/Aero.Shared.Application/Tenancy/TenantContext.cs:13-21` still re-reads the tenant from the store and replaces `_tenant` in the middle of a request. |
| N-5 | STILL OPEN | Maintainability | `Shared/Aero.Shared.Contracts/Tenancy/TenantInterfaceSettingConst.cs:1` still declares `namespace Aero.Shared.Domain`. The new code-style rules do not catch a namespace that does not match its folder. |
| N-6 | STILL OPEN | Best practice | The tenant log scope still wraps only `next` (`TenantResolutionMiddleware.cs:123-124`) and `PersistAsync` (`InboxConsumerService.cs:38`). The consumer failure is logged outside that scope, at `RabbitMqMessageBus.cs:38`. |
| N-7 | STILL OPEN | Docs | Root `CLAUDE.md:41-43` still calls `src/Flight/CLAUDE.md` "older guidance". `src/Flight/.claude/agents/web-frontend.md:3,8,12,18,26` still use `AeroFlight.*` paths and the `api` resource name. |
| N-8 | STILL OPEN | Maintainability | Comment blocks still present: `InboxProcessorJob.cs:48-54,68-73`, `TenantJobRegistrar.cs:65-66`, `FlightRuleFieldCatalog.cs:51-53,144-153`, `RuleEngine.cs:44-49` and `GetFlightsQueryHandler.cs:93-94,128-130`. |
| N-9 | STILL OPEN | Bug | Jobs are registered only in `TenantJobRegistrar.StartAsync` (`TenantJobRegistrar.cs:26-44`). A tenant added while `flight-api` runs gets no jobs until the next restart. |

---

## New findings

### N-10 (Medium, Bug). One failing tenant stops the Flight migrations, and `flight-api` then never starts
- **Evidence:** the tenant loop in `Mig/Program.cs:68-101` has no per-tenant error handling, so the first exception ends the run with a non-zero exit. The possible exceptions include an unreachable database, a failing migration and a seeder error such as a missing seed password. The tenant migrations seed a FLIGHT connection string for every airport (`TenantMig/Program.cs:73-77`), so one bad tenant database stops every later tenant.
- **Effect:** `flight-api` waits for the migrations with `WaitForCompletion(flightMigrations)` (`AppHost.cs:78`), and so does `fids-migrations` (`AppHost.cs:90`). Neither starts for any tenant. This is the same pattern that was fixed in Scanner.Api (REVIEW-REPORT item 1). Not run [unconfirmed].
- **Fix:** wrap each tenant's migrate and seed step in try/catch and log the tenant id. Go on with the other tenants, and return non-zero only at the end, if the AppHost should still see the failure.

### N-11 (Low, Security). The anonymous client-token endpoint runs PBKDF2 on every attempt and has no rate limit
- **Evidence:** `POST /{tenant}/api/auth/client-token` is `AllowAnonymous` (`Shared/Aero.Shared.WebUtilities/EndPoints/AuthEndpoints.cs:61-67`). For a known client id, every call runs PBKDF2 with 100,000 SHA-256 iterations (`ClientAppManager.cs:24`, `PasswordHasherService.cs:10,29`). The client ids are public constants (`Shared/Aero.Shared.Contracts/Tenancy/ClientAppIds.cs:5-8`). An unknown id returns before hashing (`ClientAppManager.cs:17-18`), so response times reveal which client apps exist.
- **Why it matters here:** the Flight API can be called directly, not only through the gateway. Repeated calls cost about one core per few dozen requests a second [unconfirmed], and they also allow unlimited secret guessing. The generated secrets are strong, so guessing is unlikely to succeed. This is the client-app version of REVIEW-REPORT item 3.
- **Fix:** add an ASP.NET Core rate limiter on the auth group (login, refresh, client-token), partitioned by remote address and tenant. Optionally, hash a dummy value for unknown ids.

### N-12 (Low, Security). One FIDS client secret is valid for every tenant
- **Evidence:** `TenantMig/Program.cs:47,60-61` seeds the same `ClientApps:Fids:Secret` as the `Aero.Fids` client app of every airport. The Flight API accepts it for any tenant in the route (`ClientTokenCommandHandler.cs:22`). Anyone who gets that one secret can mint `FidsService` tokens (flight read access) for every airport's Flight API.
- **Why only Low:** FIDS is one multi-tenant service and needs access to every tenant anyway, and the role is read-only. Still, the catalog is designed to hold a separate client app per tenant, and a shared secret removes that separation.
- **Fix:** accept this as intended and document it next to `fids-client-secret` in the AppHost. Alternatively, store one secret per tenant (for example `ClientApps:Fids:Secrets:{tenant}`) and have FIDS pick the secret by tenant.

### N-13 (Low, Maintainability). PostgreSQL-specific SQL lives in Application, despite the new "provider-neutral" note
- **Evidence:** `App/Aero.Flight.Application.csproj:6-7` adds `Microsoft.EntityFrameworkCore.Relational` with the comment "provider-neutral, so Application stays free of Npgsql". The SQL it exists for is PostgreSQL-only: it hard-codes the `ops` schema, quoted identifiers and `FOR UPDATE SKIP LOCKED` (`App/Scheduling/TenantQuartzRunner.cs:47-49`). Table and schema names are an Infrastructure concern, and a rename in an EF configuration would not update this string.
- **Fix:** move the claim query into Infrastructure behind a method on `IFlightDbContext`, for example `ClaimPendingOutboxIdsAsync(int, CancellationToken)`, and build the table name from the EF model (`GetTableName()`/`GetSchema()`). Then drop the Relational reference from Application if nothing else needs it.

### N-14 (Low, Performance). Npgsql tracing records the outbox and inbox polling as constant root traces
- **Evidence:** every service now traces SQL commands (`src/Aspire/Aero.ServiceDefaults/Extensions.cs:57`), and only the catalog opts out (`Shared/Aero.Shared.WebUtilities/DependencyInjections/TenantCatalogServiceCollectionExtensions.cs:29-31`). The outbox and inbox jobs run every 2 seconds per tenant (`Mig/Seeders/JobScheduleSeeder.cs:13-14`). Each run executes at least the claim query (`TenantQuartzRunner.cs:49`) in a transaction, and nothing gives the run a parent activity.
- **Effect:** about one span per second per tenant, almost all of them empty claims, each a separate root trace in the dashboard and exporter. At two tenants that is roughly 170,000 traces a day [unconfirmed]. They push the useful traces out.
- **Fix:** start an `Activity` per job run (so the spans group under it) and skip the export when nothing was claimed. A simpler option is to filter the claim statement in `AddNpgsql()` tracing options, or to sample.

### N-15 (Info, Security). The development Postgres logs the parameters of slow statements, including Flight credential hashes
- **Evidence:** the AppHost sets `log_min_duration_statement=200`, and its own comment says this logs the statement "with its duration and parameters" (`AppHost.cs:22`). The Flight database stores user password hashes and refresh-token hashes, and login, refresh and logout query by them (`Shared/Aero.Shared.WebUtilities/EndPoints/AuthEndpoints.cs:138-141`). Any of these statements that runs longer than 200 ms writes the hash into the container log [unconfirmed].
- **Why only Info:** this is the development AppHost. Hashes, not plain values, are logged.
- **Fix:** add `-c log_parameter_max_length=0` so slow statements are logged without bind values, or note the risk where the setting is defined.

### Minor leftovers (Low, Maintainability), not numbered
- `App/Metadatas/ImageUploadValidation.cs:9` was badly reformatted: `with(StringComparer.OrdinalIgnoreCase)` starts in column 0, followed by a run of spaces and the list. It compiles, but it shows that the formatting rule did not catch it.
- `Shared/Aero.Shared.Infrastructure/Aero.Shared.Infrastructure.csproj:14` (uncommitted) adds `<None Include="Extensions\EntityTypeBuilderAuditExtensions.cs" />`. The file is still compiled through the default glob, so the item does nothing except list the file twice in the IDE. It looks like an accidental Visual Studio edit; remove it.
