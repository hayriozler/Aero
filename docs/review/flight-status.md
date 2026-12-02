# Flight module re-check (status of docs/review/flight.md)

> Update, 2026-12-02 (evening): **C4 is FIXED.** A new flight defaults to type `J` (scheduled passenger), a blank type keeps the current one, and the create requests no longer require it, so the seasonal job, creator job, inbound creates and the API all produce a valid foreign key. Tests in `tests/Aero.Flight.Tests`. Still open from C4: the seasonal job ends its run at the first failing candidate, and an unknown type code gives a 500. **C2 (role-permission save) is FIXED** in Shared. The AppHost now passes `Jwt__Key` to `flight-api` through a `flight-jwt-key` parameter.

Re-checked 2026-12-02 against the current tree (HEAD 5022c1f plus uncommitted Shared edits). Static read only; nothing built or run. Paths are in the new layout (`src/Flight/...`, `src/Shared/...`). Abbreviations: `Api` = `src/Flight/Aero.Flight.Api`, `App` = `src/Flight/Aero.Flight.Application`, `Infra` = `src/Flight/Aero.Flight.Infrastructure`, `Web` = `src/Flight/Aero.Flight.Web`.

## Summary

- FIXED: 4 (C1, C3, H9, M12)
- CHANGED: 3 (H3, H10, Location-header low item)
- STILL OPEN: everything else (C2, C4, H1, H2, H4-H8, M1-M11, M13-M15, and most Low items)
- CANNOT TELL: 0 (H6 and part of M8/M11 stay [unconfirmed] at runtime)
- NEW: 4

Top 3 to do: (1) C2 `SetRolePermissionsCommandHandler` still deletes every permission and re-adds none (`src/Shared/Aero.Shared.Application/Handlers/RolePermissions/SetRolePermissionsCommandHandler.cs:18-25`); (2) C4 flights created by the seasonal job, the creator job and inbound creates have no flight type and fail the FK; (3) H1/H5/H6/H7 event and rule-engine correctness (resource-count rules duplicate, delete publishes "updated", created events carry id 0, unknown inbox types block the inbox).

---

## Critical

| ID | Status | Evidence |
|---|---|---|
| C1 | FIXED | `Api/Endpoints/Identities/UserEndpoints.cs:25,36,48,58,68,78,93,104` and `RoleEndpoints.cs:23,32,44,59,77,85,96,111,119` now use `RequireAuthorization(Permissions.UserManage / RoleManage)` on every route. `Program.cs:70-71` registers `PermissionPolicyProvider` and `PermissionAuthorizationHandler`. No endpoint test exists (see H10). |
| C2 | STILL OPEN | `src/Shared/Aero.Shared.Application/Handlers/RolePermissions/SetRolePermissionsCommandHandler.cs:18-25`: rows removed, insert loop still commented out (lines 21-23). Unchanged. |
| C3 | FIXED | `Web/Program.cs:49` now `https+http://flight-api`, matching `src/Aspire/Aero.AppHost/AppHost.cs:66` (`AddDotnetProject("flight-api", ...)`) and the `WithReference(flightApi)` at line 76. Runtime resolution [unconfirmed]. |
| C4 | STILL OPEN | `src/Flight/Aero.Flight.Domain/Ops/OpsFlight.cs:13` default `""`; `Infra/Persistence/Configurations/Flights/FlightConfiguration.cs:20,41` required, length 1, FK to FlightType. `App/Scheduling/SeasonalFlightScheduleProcessorJob.cs:60-66,92-98` and `FlightCreatorJob.cs:44-45` never set it; `FlightCreationService.cs:55,95` sets it only if the input has one. Nothing changed. |

## High

| ID | Status | Evidence |
|---|---|---|
| H1 | STILL OPEN | `App/OpsFlights/Commands/FlightUpdateService.cs:31,67` still `Include(f => f.Routings)` only; `App/Rules/FlightRuleFieldCatalog.cs:156-175` `RequireCount` still compares to `OpsGates/OpsBelts/OpsCounters.Count`. |
| H2 | STILL OPEN | `Web/Services/Identity/AdminModels.cs:3` `RoleDto(int Id, ...)`; `Web/Services/ApiClient.cs:48-71` still `int roleId`, sends `{ roleId }`; `Web/Pages/Admin/EditUserRolesDialog.razor:57,62` passes `role.Id`. |
| H3 | CHANGED | The 15-minute constant is gone: `src/Shared/Aero.Shared.Infrastructure/Services/JwtTokenService.cs:17` uses `jwtOptions.ExpiryMinutes` (480 in `Api/appsettings.json:12`, default 480 in `JwtOptions.cs`). Web still discards the refresh token and rejects the cookie at expiry (`Web/Program.cs:36-45`), so users are signed out after 8 hours instead of 15 minutes. No refresh. Low impact now. |
| H4 | STILL OPEN | `src/Aspire/Aero.ServiceDefaults/Extensions.cs:31` `AddStandardResilienceHandler()` with no `DisableForUnsafeHttpMethods()`. Only occurrence in the repo. |
| H5 | STILL OPEN | `Infra/Persistence/Interceptors/FlightOutboxInterceptor.cs:76` flight entries are handled only for Added/Modified; a deleted flight's cascaded children go through the `Deleted` branches (lines 80-100) and emit `*.updated`. No `deleted` routing key. |
| H6 | STILL OPEN [unconfirmed at runtime] | Ids use `UseSequence` (`ArrivalFlightConfiguration.cs:28`, `DepartureFlightConfiguration.cs:28`), so the value is only known after the insert; the payload is built in `SavingChangesAsync` (interceptor lines 55-60, 77-79). |
| H7 | STILL OPEN | `App/Scheduling/InboxProcessorJob.cs:47-48` still `continue` for an unknown message type, leaving the row pending. |
| H8 | STILL OPEN | `App/OpsFlights/Queries/GetFlightsQueryHandler.cs:57-62` still `ToListAsync` then pair, sort, page in memory; `App/Resources/GetGanttItemsQueryHandler.cs:32-62` still `ToListAsync` without a range filter. Only index is the unique `(AirlineCode, FlightNumber, FlightDate)` (`ArrivalFlightConfiguration.cs:30`, `DepartureFlightConfiguration.cs:30`). |
| H9 | FIXED (key) with a follow-up | `Api/appsettings.json:9-13` no longer contains `Jwt:Key`; `Api/Program.cs:46` throws if it is absent. The old key is still in git history, so rotate it. See NEW-2 for the AppHost gap. |
| H10 | CHANGED | `tests/Aero.Flight.Tests/OpsFlightTests.cs` now exists but has one test (OpsFlight is abstract base). No authorization matrix, no EF, no handler, no Web contract tests. `tests/Aero.Architecture.Tests` covers layering only. |

## Medium

| ID | Status | Evidence |
|---|---|---|
| M1 | STILL OPEN | `App/OpsFlights/Resources/FlightResourceService.cs:48-49` and `Domain/Ops/Resources/ResourceBase.cs:22-26` `SetPlan` assigns both values; `RecordActual` the same. |
| M2 | STILL OPEN | `App/OpsFlights/InboundProcessors/FlightInboundProcessor.cs:82-84` lookup by `r.Id == resourceId` without `FlightId`. |
| M3 | STILL OPEN | `App/OpsFlights/Commands/UpdateFlightSteps.cs:62,64` `UpdateAircraft(..., null)` and `UpdateParkPosition(f.ParkPositionCode)` unchanged. |
| M4 | STILL OPEN | `App/OpsFlights/Validators/ArrivalCreateRequestValidator.cs:16-20` still 10/20/20/10 versus column size 1 (`FlightConfiguration.cs:20`). |
| M5 | STILL OPEN | `Api/Program.cs:76-77` only `RuleValidationExceptionMiddleware`; no `IExceptionHandler` or `AddProblemDetails` in Flight. |
| M6 | STILL OPEN | `src/Shared/Aero.Shared.Application/Handlers/Audits/AuditQueryHandler.cs:16` `int.Parse(query.Id)`. |
| M7 | STILL OPEN | `App/OpsFlights/Routings/RoutingCommands.cs:50-52,69-71,93-95` save, then `RefreshAsync`. |
| M8 | STILL OPEN | `FlightCreationService.cs:44,84` use `input.Sta.Date`; `FlightInboundProcessor.cs:36,47` use `UtcDateTime.Date`. |
| M9 | STILL OPEN | No concurrency token or `xmin` in Flight or Shared code (grep). |
| M10 | STILL OPEN | `src/Shared/Aero.Shared.Infrastructure/Interceptors/AuditInterceptor.cs:89` second `SaveChangesAsync(CancellationToken.None)` in `SavedChanges`. |
| M11 | STILL OPEN | `Infra/Messaging/RabbitMqMessageBus.cs:39` `requeue: true`, `:73` `mandatory: false`, `:12,19,49` channels with no confirms or QoS. |
| M12 | FIXED | `App/Aero.Flight.Application.csproj:12-14` references only Shared.Application, Contracts, Domain. `IMessageBus` is in `App/Messaging/IMessageBus.cs:14`; no `AeroFlightDbContext` use in App (grep); `Infra/DependencyInjection.cs:46-47` maps `IFlightDbContext` and `IDataStoreContext`. `Shared.Infrastructure` references only Shared.Application and Domain. |
| M13 | STILL OPEN | `Web/Services/Identity/AdminModels.cs`, `Web/Services/Flights/FlightModels.cs` are still hand copies. |
| M14 | STILL OPEN | `Web/Services/ApiClientBase.cs:19,23` still reads `httpContextAccessor.HttpContext`. |
| M15 | STILL OPEN | `App/OpsFlights/Queries/GetArrivalFlightDetailQueryHandler.cs:14` still `Include(x => x.Routings)` only. |

## Low

| Item | Status | Evidence |
|---|---|---|
| Open redirect `/\host` | STILL OPEN | `Web/Endpoints/Auth/AuthEndpoints.cs:36` `['/', not '/', ..]` still accepts `/\`. |
| SVG upload | STILL OPEN | `App/Metadatas/ImageUploadValidation.cs:9`. |
| Login ignores `ExpirationDate` | STILL OPEN | `Shared/.../Logins/LoginCommandHandler.cs:19` checks `IsActive` only; refresh the same (`RefreshTokenCommandHandler.cs:21`). No lockout. |
| `Location` header literal | CHANGED, mostly unchanged | `Api/Endpoints/Flights/FlightResourceEndpoints.cs:99` builds `$"{basePath}/{result.Id}"`; the prior literal `{flightId:long}` was not re-traced, and there is still no tenant prefix. |
| `Expression.Constant(id)` | STILL OPEN | `App/Metadatas/Handlers/MetadataGetQueryHandler.cs:26`. |
| Stale `AeroFlight.Migrations` name | STILL OPEN | `Infra/Persistence/AeroFlightDbContextFactory.cs:13`; `src/Fids/Aero.Fids.Infrastructure/Persistence/FidsDbContextFactory.cs:11`; `src/Shared/Aero.Shared.WebUtilities/DependencyInjections/TenantCatalogServiceCollectionExtensions.cs:26`. The runtime registration is correct (`Infra/DependencyInjection.cs:38` `Aero.Flight.Migrations`). |
| `FrameworkMetadata` / `ProjectMetadata` | STILL OPEN | `Infra/Aero.Flight.Infrastructure.csproj:4,13-14` (paths still `AeroFlight.*`); `Domain` csproj `InternalsVisibleTo` still `AeroFlight.Infrastructure` (`Aero.Flight.Domain.csproj:4`). |
| Misleading sequence names | NOT RE-VERIFIED | Arrival and departure belts use `FlightResourceSequence` (`ArrivalBeltConfiguration.cs:15`, `DepartureBeltConfiguration.cs:15`); routings differ (`DepartureRoutingConfiguration.cs:12`). Ids remain unique per table. |
| `FlightCreatorJob` seeded enabled | STILL OPEN | `src/Flight/Aero.Flight.Migrations/Seeders/JobScheduleSeeder.cs:12`. |
| `PostgresRetryStrategy` not on Flight context | STILL OPEN | Used only in `src/Scanner/Aero.Scanner.Api/Program.cs:37`; not in `Infra/DependencyInjection.cs:37-39`. |

## `src/Flight/CLAUDE.md`

STILL OPEN and now worse: it still says .NET 10, `AeroFlight.*` names, `IEventDispatcher` (line 152), FluentAssertions as Apache 2.0 (line 126). The root `CLAUDE.md:38-42` already marks it as written for a previous layout, so the staleness is acknowledged but not fixed.

---

## New problems

### NEW-1 (Medium). Role/permission management lost its safety net while C2 is open
With C1 fixed, `PUT /api/roles/{roleName}/permissions` now needs `RoleManage`, but still wipes the role (C2). Anyone with that permission can lock out every non-Admin role in one call. Same fix as C2.

### NEW-2 (Medium). AppHost does not give `flight-api` a JWT key
`src/Aspire/Aero.AppHost/AppHost.cs:66-72` sets no `Jwt__Key` for `flight-api` (it does for `fids-service`, line 98). With the committed key removed, `Api/Program.cs:46` throws at startup unless the developer has a user secret (`Api/Aero.Flight.Api.csproj` has a `UserSecretsId`). Neither README nor AppHost explains this (no "jwt" match in `README.md`). Fix: add a `flight-jwt-key` parameter like `fids-jwt-key`, and document it. The same key must reach every project that validates Flight tokens.

### NEW-3 (Low). `ILoginClaimsProvider` extras can override standard claims
`src/Shared/Aero.Shared.Application/Handlers/Logins/LoginSession.cs:27-31` merges provider claims (last writer wins) and `JwtTokenService.cs:29-33` adds them to the token after `sub`, `tenant` and before roles, with no reserved-name filter. A provider that returns `role`, `tenant` or `sub` would silently change authorization. Flight and Fids register no provider, so nothing is exposed today. Fix: reject reserved claim types in `LoginSession`. The same dictionary is also copied unfiltered into `LoginResponse.Claims`, which Flight Web ignores.

### NEW-4 (Low). Stale `AeroFlight.*` project paths in Infrastructure csproj
Part of the existing Low item, but now visible as dead text after the move: `Infra/Aero.Flight.Infrastructure.csproj:13-14` points to `..\AeroFlight.Contracts\...`, which no longer exists. The items are ignored by MSBuild, so the build still passes.
