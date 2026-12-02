# Flight module code review

Scope: `D:\SourceCodes\Z&M\Aero\Flight`, `Migrations\Aero.Flight.Migrations`, and the Shared code Flight calls at runtime. Static review only; nothing was built, run or tested. "Confirmed" means the code path was read end to end. Items marked **Not confirmed at runtime** rest on framework behaviour I did not execute.

Paths are relative to the repo root. Abbreviations: `Api` = `Flight/Aero.Flight.Api`, `App` = `Flight/Aero.Flight.Application`, `Infra` = `Flight/Aero.Flight.Infrastructure`, `Web` = `Flight/Aero.Flight.Web`.

Checked and found OK: handler and validator DI registrations for the mapped endpoints (no missing registration found); flight and resource ids are unique across the TPC tables (shared sequences); flight, resource and metadata API routes used by the Web resource tables match.

---

## Critical

### C1. Any authenticated user can make themselves Admin
`Api/Endpoints/Identities/UserEndpoints.cs:19,40,55,68,79`; `Api/Endpoints/Identities/RoleEndpoints.cs:25,46,61`

The groups only call `.RequireAuthorization()`. `POST /api/users`, `PUT /api/users/{id}`, `POST /api/users/{id}/roles`, `DELETE /api/users/{id}/roles/{roleName}`, `POST /api/roles` and `PUT /api/roles/{name}` have no permission requirement. The read-only `viewer` user can `POST /{tenant}/api/users/{ownId}/roles` with `{"roleName":"Admin"}` and has full access at the next login. Only the user literally named `admin` is protected.

Fix: put `RequireAuthorization(Permissions.UserManage)` / `RoleManage` on the groups, and add a 403 integration test per endpoint.

### C2. Saving role permissions deletes all of them
`Shared/Aero.Shared.Application/Handlers/RolePermissions/SetRolePermissionsCommandHandler.cs:18-25`

Existing rows are removed, and the code that adds the new ones is commented out. `PUT /api/roles/Operator/permissions` returns 204 and leaves the role with no permissions.

Fix: restore the insert loop, validating codes against `Permissions.All` plus `FlightPermissions.All` (the commented version only used `Permissions.All`, which would still drop every flight permission). Return 404 for an unknown role.

### C3. Flight Web cannot reach Flight API under the AppHost
`Web/Program.cs:50-90` versus `Host/AppHost.cs:77,86-87`

All typed clients use `https+http://api`; the AppHost resource is `flight-api`. Web's appsettings and launch profiles define no `services:api` override, so service discovery cannot resolve the host and every call, including login, fails. **Not confirmed at runtime.**

Fix: use `https+http://flight-api`, ideally from one constant.

### C4. Flights without a flight type violate the FK: seasonal generation, the creator job and some inbound creates always fail
`App/Scheduling/SeasonalFlightScheduleProcessorJob.cs:60,92`; `App/Scheduling/FlightCreatorJob.cs:44-45`; `App/OpsFlights/Commands/FlightCreationService.cs:55,95`; `Flight/Aero.Flight.Domain/Ops/Flight.cs:13`

`FlightTypeCode` defaults to `""`, is required, and has FK `FK_ArrivalFlight_FlightType_FlightTypeCode`. The seeded flight types contain no empty code. The seasonal job and creator job never set it, and inbound `*FlightCreated` messages may omit it. `SaveChanges` throws; `TenantQuartzRunner` logs a warning, so the seasonal job silently creates nothing (the first failure also ends the run). A tenant rule that sets `FlightTypeCode` on create would mask this.

Fix: require a flight type in the domain factory, add it to the seasonal schedule model (or a configured default), and isolate failures per candidate.

---

## High

### H1. Resource-count rules add duplicate resources on every update
`App/Rules/FlightRuleFieldCatalog.cs:156,162-171` (and the park position variant); `App/OpsFlights/Commands/FlightUpdateService.cs:32,68`; `App/OpsFlights/Commands/UpdateFlightFieldCommands.cs:22,45,64`

`RequireCount` compares the target with `OpsGates.Count` / `OpsBelts.Count` / `OpsCounters.Count` / `ParkPositions.Count`. Update paths load at most `Routings`, so the count is 0 and a "require 2 gates" rule on `FlightUpdated` adds 2 more gates on each save. Conditions on `Gates`, `Belts`, `Counters` also see null. On the status/terminal/registration paths (and inbound patches) `Routings` is not loaded either: Origin/Destination conditions see `""`, and a `DivertAirportCode` action (`:142`) calls `UpdateOrigin("")`, adding a second leg 0 with an empty code.

Fix: load the full aggregate in one shared method used by every path that runs the rule engine.

### H2. Web role administration is wired to an `int` role id that the API does not have
`Web/Services/Identity/AdminModels.cs:3`; `Web/Services/ApiClient.cs:49-71`; `Web/Pages/Admin/EditUserRolesDialog.razor:57,62`

The API's `RoleResponse` is keyed by `Name`; `RoleDto.Id` therefore deserializes as 0 for every role. Assign sends `{roleId}` where the API expects `roleName` (500). Permissions, delete, remove-role and audit all target role "0". The UI reports success for the permission save while nothing useful happens.

Fix: use the shared contract types and pass the role name.

### H3. Web users are signed out after 15 minutes
`Shared/Aero.Shared.Infrastructure/Services/JwtTokenService.cs:12`; `Web/Program.cs:30-45`; `Web/Services/Identity/LoginResult.cs`

The access token lives 15 minutes (the configured `ExpiryMinutes` is ignored). Web discards the refresh token and rejects the cookie when the access token expires. In an open Blazor circuit the cookie is not revalidated, so API calls just start returning 401.

Fix: keep the refresh token server side and refresh in a delegating handler.

### H4. Web HTTP clients retry non-idempotent requests
`ServiceDefaults/Extensions.cs:31`

`AddStandardResilienceHandler()` retries POST/PUT/DELETE by default. A create that commits and then times out or returns 500 is sent again, giving duplicate resources, delays, services or code shares (those have no unique key). 

Fix: `options.Retry.DisableForUnsafeHttpMethods()`.

### H5. Deleting a flight publishes "updated", and there is no delete event
`Infra/Persistence/Interceptors/FlightOutboxInterceptor.cs:65-98`; `App/OpsFlights/Handlers/DeleteArrivalFlightCommandHandler.cs:63`

A `Deleted` flight entry is ignored, but its cascaded routings and resources are tracked as `Deleted`, so the interceptor loads the still-existing row and emits `flight.arrival.updated` / `flight.departure.updated`. Consumers such as FIDS keep showing the flight.

Fix: handle `Deleted` flights explicitly and add `flight.*.deleted` routing keys.

### H6. "Created" events carry a wrong flight id
`Infra/Persistence/Interceptors/FlightOutboxInterceptor.cs:65-79`

The payload is built in `SavingChanges`, before the sequence value exists. `flight.Id` and child `FlightId` are still 0 on the entities and the tracker holds temporary values, so `flight.arrival.created` cannot be correlated with later updates. Several new flights of one type in one save would also collapse into one group. **Not confirmed at runtime.**

Fix: assign ids before save (HiLo) or write the outbox row after the insert inside the same transaction.

### H7. Unhandled message types block the inbox permanently
`App/Scheduling/InboxProcessorJob.cs:47`; `App/Scheduling/TenantQuartzRunner.cs:45-46`; `Infra/Messaging/InboxConsumerService.cs`

The consumer binds `#` and stores everything. A row with no processor (`schedule.*`, `mvt.received`, `ldm.received`, any typo) is skipped with `continue` and stays pending. Claiming is `ORDER BY Id LIMIT 20`, so after 20 such rows no later message is ever processed.

Fix: mark unknown types failed (dead-letter) with a log entry.

### H8. Flight list and Gantt load whole tables into memory
`App/OpsFlights/Queries/GetFlightsQueryHandler.cs:59-90`; `App/Resources/GetGanttItemsQueryHandler.cs:31-60`

The list materializes every matching arrival and departure, with correlated collections, then pairs, sorts and pages in memory. Without dates that is all history. The Gantt queries have no database filter at all; the date range is applied after `ToListAsync`. Response time grows linearly with retained data. There is also no index usable for a `FlightDate`-only filter (the unique index leads with `AirlineCode`) or for `Sta`/`Std`.

Fix: require or default a date window, filter and page in SQL, add `FlightDate`, `Sta`, `Std` indexes.

### H9. JWT signing key committed to the repository and used at runtime
`Api/appsettings.json:10`; `Host/AppHost.cs:77-83`

A literal key (it looks like a development placeholder) is tracked in git, and the AppHost does not override `Jwt__Key` for `flight-api` as it does for FIDS. Anyone with repository access can mint an Admin token for any tenant on a deployment that keeps it.

Fix: remove it, supply from user secrets / environment, fail startup if absent.

### H10. No tests for the Flight module
No Flight test project exists in the solution (the only test project is TextMessageParser's). `CLAUDE.md` calls unit and integration tests mandatory with 90% coverage. C1, C2, C4, H1, H2 and H5 would each be caught by a basic test. Start with an authorization matrix over all endpoints, DI/startup, EF integration tests for create/update/delete, and Web client contract tests.

---

## Medium

- **M1. Inbound resource patch wipes values.** `App/OpsFlights/Resources/FlightResourceService.cs:48-49`: a message with only `EndPlan` calls `SetPlan(null, end)` and erases `BeginPlan`; same for actuals. Fix: coalesce with current values.
- **M2. Inbound resource lookup by id ignores the flight.** `App/OpsFlights/InboundProcessors/FlightInboundProcessor.cs:84`: a wrong `ResourceId` updates or deletes another flight's resource. Add `&& r.FlightId == flightId`.
- **M3. Full update clears fields the request does not carry.** `App/OpsFlights/Commands/UpdateFlightSteps.cs:62,64`: every edit sets `AircraftOwner` and `CurrentParkPositionCode` to null (the inbound patch of `ParkPositionCode` also clears the latter).
- **M4. Validator limits exceed column sizes.** `App/OpsFlights/Validators/ArrivalCreateRequestValidator.cs:16-20` (and update/departure): FlightTypeCode 10 vs column 1, CallSign 20 vs 8, AircraftCode 20 vs 10, AircraftTypeCode 10 vs 5, StatusCode 10 vs 5. Over-length input passes validation and returns 500.
- **M5. No exception mapping.** `Api/Program.cs:79-83`: only `RuleValidationException` is handled. Unknown airport (`KeyNotFoundException`), duplicate username/role, season in use, protected admin, FK/unique violations all return 500. Add `IExceptionHandler` + ProblemDetails (do not reuse `ExceptionHandlingMiddleware` as is: it returns `ex.Message`).
- **M6. Role audit endpoint throws.** `Shared/.../Handlers/Audits/AuditQueryHandler.cs:16`: `int.Parse(query.Id)` with a role name gives `FormatException` for `GET /api/roles/{name}/audit`.
- **M7. Routing changes are half-committed.** `App/OpsFlights/Routings/RoutingCommands.cs:53,71,95`: the leg is saved first, then country type is resolved; an unknown airport returns 500 but the invalid leg stays, and later saves of that flight keep failing. Validate first and save once.
- **M8. FlightDate and date matching use the UTC date.** `FlightCreationService.cs:44`, `FlightInboundProcessor.cs:36,47`: Web converts local time to UTC, so a flight at 01:00 local in a UTC+3 airport is filed on the previous day, affecting duplicate checks and "today" views. Also, non-zero-offset `DateTimeOffset` values from API clients or messages are rejected by Npgsql for `timestamptz` (not confirmed at runtime). Normalize to UTC and derive FlightDate in the tenant time zone.
- **M9. Concurrency is unprotected.** No concurrency tokens anywhere; duplicate checks and auto-linking are check-then-act. Two operators silently overwrite each other; two flights can claim the same linked partner. Add `xmin` tokens, map conflicts to 409.
- **M10. Audit is not atomic.** `Shared/.../Interceptors/AuditInterceptor.cs:89`: audit rows are written by a second `SaveChanges` after the first has committed (when there is no explicit transaction). A failure there reports an error for a change that persisted and loses the audit.
- **M11. Messaging reliability.** `Infra/Messaging/RabbitMqMessageBus.cs:11,38,72`: publisher confirms are not enabled and `mandatory` is false, yet rows are marked published; consumer failures are requeued immediately and forever (hot loop during a DB outage); no prefetch limit. Load-only changes (`FlightLoadInfo`) appear not to emit an event because only the owner entry's state is examined (not confirmed).
- **M12. Layering.** `App/Aero.Flights.Application.csproj:14` references Infrastructure; handlers use `AeroFlightDbContext` directly; `IMessageBus` and outbox abstractions live in Infrastructure; `Shared.Application` references `Shared.Infrastructure`. This contradicts `CLAUDE.md`. Either define abstractions in Application or update the stated architecture.
- **M13. Web duplicates API contracts.** `Web/Services/Flights/FlightModels.cs`, `Identity/AdminModels.cs`, `LoginResult.cs`: hand-copied records drift silently (H2 is the result). Move response types to Contracts.
- **M14. `IHttpContextAccessor` for token and tenant in interactive Blazor Server.** `Web/Services/ApiClientBase.cs`: `HttpContext` is not guaranteed during circuit events; a null context sends a request with no tenant prefix and no token. Use `AuthenticationStateProvider` or circuit-scoped token storage.
- **M15. Detail endpoints always return empty resource fields.** `App/OpsFlights/Queries/GetArrivalFlightDetailQueryHandler.cs:15` (and departure): only `Routings` is included, so `Gates`, belts, counters and statuses are null. No current Web page reads them; other API clients would be misled.

---

## Low

- `Web/Endpoints/Auth/AuthEndpoints.cs:36`: the local-URL check accepts `/\host`, which browsers treat as protocol-relative (open redirect). Also reject a backslash in position 1.
- `App/Metadatas/ImageUploadValidation.cs:9`: SVG accepted and content type trusted from the client; stored script risk if the image is ever served same-origin. Drop SVG or sanitize, and sniff magic bytes.
- `Shared/.../Handlers/Logins/LoginCommandHandler.cs:19`: `ExpirationDate` is not checked (nor in refresh); no lockout or rate limit on login.
- `Api/Endpoints/Flights/FlightResourceEndpoints.cs:99` and the other sub-resource endpoints: `Location` header contains the literal `{flightId:long}` and no tenant prefix.
- `App/Metadatas/Handlers/MetadataGetQueryHandler.cs:26`: `Expression.Constant(id)` inlines the value, producing a new query shape per id (EF and PostgreSQL plan cache churn). Use a captured variable.
- `Infra/Persistence/AeroFlightDbContextFactory.cs:13` and `Shared/.../TenantCatalogServiceCollectionExtensions.cs:24`: stale migrations assembly name `AeroFlight.Migrations`.
- `Infra/Aero.Flights.Infrastructure.csproj:4,13-14`: `FrameworkMetadata` / `ProjectMetadata` are not MSBuild items that do anything (looks like a bad rename of `FrameworkReference` / `ProjectReference`). `Domain` csproj has a stale `InternalsVisibleTo`.
- Arrival flights, belts and routings are configured with the "Departure..." sequence names (the last `UseSequence` on the shared base property wins). Ids stay unique, but the configuration is misleading.
- `FlightCreatorJob` generates random flights and is seeded as enabled in every environment (`Migrations/.../Seeders/JobScheduleSeeder.cs`). Make it debug/demo only before fixing C4, or it will start writing fake flights.
- `PostgresRetryStrategy` exists but is not configured on the Flight context.

---

## `Flight/CLAUDE.md` is out of date

- .NET 10 (code targets .NET 11); project and folder names (`AeroFlight.*` vs `Aero.Flight.*` / `Aero.Flights.*`); AppHost, ServiceDefaults and FIDS now live outside `Flight`.
- "FIDS has no own database" (AppHost provisions `fids`).
- `IEventDispatcher` does not appear in the Flight code read.
- Routing key table: the interceptor emits only `flight.{arrival|departure}.{created|updated}`; status/gate/belt/counter/delay/cancelled/diverted keys are never published by it.
- Status values listed do not match the codes (`SKD`, `XLD`, `OFB`, ...). Multi-tenancy, Quartz jobs, outbox/inbox and the rule engine are not described.
- The package policy lists FluentAssertions; version 8 and later is commercially licensed, which conflicts with the policy.
