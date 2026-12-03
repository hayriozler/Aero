# Status re-check: Scanner and TextMessageParser, 2026-12-03 (old report: scanner-tmp.md, 2026-11-30)

Checked on 2026-12-03 against HEAD c68ec97 (the working tree has no uncommitted changes under src/ or tests/). I only read the code. Nothing was built, run or tested. I read every old finding against the current files, and I read the diff `0535272..HEAD` for src/Scanner, src/TextMessageParser, src/Shared and the two test projects. That diff covers the TextMessageParser split into Domain/Contracts/Application/Infrastructure/Api, tenant settings in the catalog, the migrations reset, the multi-tenant Scanner (ScannerTenantMiddleware, ScannerTenantResolver, CompanyScope) and the multi-tenant TextMessageParser (X-Tenant-Id, TenantHeaderMiddleware, per-tenant processing loop). Anything that depends on runtime behaviour is marked **[unconfirmed]**.

Path shorthands: `SAPI/` = src/Scanner/Aero.Scanner.Api, `WEB/` = src/Scanner/Aero.Scanner.WebApp, `MOB/` = src/Scanner/Aero.Scanner.Mobile, `SMIG/` = src/Scanner/Aero.Scanner.Migrations, `TAPI/` = src/TextMessageParser/Aero.TextMessageParser.Api, `TAPP/` = ...TextMessageParser.Application, `TDOM/` = ...TextMessageParser.Domain, `TINF/` = ...TextMessageParser.Infrastructure, `TMIG/` = ...TextMessageParser.Migrations, `TMPT/` = tests/Aero.TextMessageParser.Api.Tests, `SHR/` = src/Shared.

The owner has decided two things, and this report does not count them as problems: the TextMessageParser endpoints are anonymous (they now require `X-Tenant-Id`), and the Shared audit endpoint is open to all Scanner roles.

## Summary

- C1-C13 (Scanner did not compile): 13 FIXED, unchanged since the last report.
- Findings 1-26: 7 FIXED (1, 2, 3, 8, 9, 10, 11), 5 CHANGED (7, 12, 21, 22, 25), 14 STILL OPEN (4, 5, 6, 13, 14, 15, 16, 17, 18, 19, 20, 23, 24, 26), 0 CANNOT TELL.
- Previous report's NEW items N1-N6: 2 FIXED (N1, N2), 4 STILL OPEN (N3, N4, N5, N6).
- All old numbered items together (45): 22 FIXED, 5 CHANGED, 18 STILL OPEN, 0 CANNOT TELL. Low items: 3 FIXED, 7 STILL OPEN (table below).
- NEW: 12 (1 High, 3 Medium, 8 Low), listed as N-1 to N-12 at the end.
- Tenancy is mostly right. Every TextMessageParser path (request, background loop, migrations) builds its DbContext from the scoped `ITenantContext` and fails if no tenant is set (TINF/DependencyInjection.cs:21-24, SHR/Aero.Shared.Application/Tenancy/TenantContextExtensions.cs:5-11), so nothing silently falls back to a default database. The weak spots are the Scanner startup seeding (N-1), Scanner requests that arrive with no tenant (N-5) and the WebApp's hard-coded default tenant (N-6).
- Cross-company access in Scanner is fixed for flights, bags, containers and the dashboard (CompanyScope + `OwnedBy`). The CompanyScope tests run the real filters (tests/Aero.Scanner.Tests/CompanyScopeQueryTests.cs).

**Top 3 to do**

1. N-1: Scanner.Api startup seeds every active tenant and throws if any one of them has no `SCANNER.ConnectionString`, has the SCANNER interface disabled, or has a database that cannot be reached. The whole API then does not start. Skip tenants without the setting, and catch and log errors per tenant (or move seeding into Scanner.Migrations).
2. TextMessageParser parser defects 4, 5 and 14. A `.U` line with an empty class or flight field throws `IndexOutOfRangeException`. `.W` field 4 is stored unchecked into a 10-character column, and a `DbUpdateException` then causes a retry. `.F` is only conditional and `.I` is parsed but never mapped. All three fixes are small.
3. Fix the WebApp calls that cannot succeed and stop swallowing their errors (22, N-3). The calls to `/api/bags` (both clients), `DELETE /api/hht/{id}` and `DELETE /api/handling-contracts/{id}` hit routes that do not exist. `/api/handling-contracts` refuses airport admins even though the page lets them in. Also delete or re-skip the empty "reproduction" tests that now pass without testing anything (N-2).

## C1-C13. Compile root causes (all FIXED)

| # | Status | Evidence |
|---|---|---|
| C1 | FIXED | Identity types come from `Aero.Shared.Domain.Identity` (SAPI/Services/DataSeedService.cs:10). |
| C2 | FIXED | Shared User plus `ScannerUserProfile` (SAPI/Endpoints/UserEndpoints.cs:6,131-140). |
| C3 | FIXED | `IPasswordHasherService` injected (UserEndpoints.cs:109,131,217,225). |
| C4 | FIXED | `SystemConfigurationLog` set at SAPI/Persistence/AeroScanDataContext.cs:71. |
| C5 | FIXED | Shared audit configurations applied (AeroScanDataContext.cs:13,78). |
| C6 | FIXED | `Aero.Shared.Contracts.*` used (UserEndpoints.cs:10-11). |
| C7 | FIXED | `IDataStoreContext`/`DataStoreContext` registered (SAPI/Program.cs:55-56); tenancy at :59-65; `AddSharedAuth` at :68. |
| C8 | FIXED | Shared `MapAuthEndpoints`/`MapAuditEndpoints` (Program.cs:117-118). |
| C9 | FIXED | JwtBearer and Bogus referenced (SAPI/Aero.Scanner.Api.csproj:12-13). |
| C10 | FIXED | Base `UserSet` used (UserEndpoints.cs:75). |
| C11 | FIXED | WEB csproj references Shared.Contracts and Scanner.Contracts only (WEB/Aero.Scanner.WebApp.csproj:26-28); no Infrastructure. |
| C12 | FIXED | `LoginResponse.Claims` read in WEB/Services/SessionPrincipalFactory.cs:19-22. |
| C13 | FIXED | `ScannerCreateUserRequest`/`ScannerUpdateUserRequest` (UserEndpoints.cs:34,38). |

## Findings 1-26

### Critical

| # | Status | Severity | Category | Evidence |
|---|---|---|---|---|
| 1 | FIXED | Critical | Bug | No `ScannerUser` cast. Users are created with `User.Create` and then get a profile (UserEndpoints.cs:131-140). |
| 2 | FIXED | Critical | Bug | `Aero.Scanner.Migrations` exists with one `InitialCreate` (SMIG/Migrations/20261203114922_InitialCreate.cs). It migrates every tenant that has `SCANNER.ConnectionString` and skips the others (SMIG/Program.cs:42-63). The history table is `references.MigrationHistory` in both the API and the migrations (SAPI/Program.cs:39, SMIG/ScannerMigrationsConfiguration.cs:11,189). Whether the snapshot matches the model is [unconfirmed] (I did not run `has-pending-model-changes`). |
| 3 | FIXED | Critical | Security | Company claims come from `ScannerLoginClaimsProvider` (SAPI/Services/ScannerLoginClaimsProvider.cs:13-37) and the tenant claim from `LoginSession` (SHR/Aero.Shared.Application/Handlers/Logins/LoginSession.cs:40) through `JwtTokenService.cs:26-27`. The policies read them (SAPI/Extensions/InstallServices.cs:48-75). Still no integration test that logs in and then makes a protected call. |

### High

| # | Status | Severity | Category | Evidence |
|---|---|---|---|---|
| 4 | STILL OPEN | High | Bug | TDOM/Elements/ElementU.cs:24 `parsedText[4].Span[0]` and :29 `parsedText[7].Span[2]`. The validator skips empty fields (TDOM/Elements/Validators/ElementUValidator.cs:18), so `.U/.../ /` throws `IndexOutOfRangeException`. The code moved but did not change. |
| 5 | STILL OPEN | High | Bug | `.W` field 4 is stored as `UncheckedWeight` when it is not a unit (TDOM/Elements/BaggageWeightElement.cs:34), into a `HasMaxLength(10)` column (TINF/Persistence/Configurations/ParsedMessageConfiguration.cs:28). The validator checks field 4 only when it is a unit (BaggageWeightElementValidator.cs:55). `DbUpdateException` still counts as transient (TAPP/Services/FailureClassifier.cs:14), so an over-long value is retried until the attempt limit. |
| 6 | STILL OPEN | High | Bug | The claim subquery is ordered (TINF/Persistence/TextMessageParserDbContext.cs:25), but the claimed batch is processed with `Parallel.ForEachAsync` (TAPP/Services/MessageProcessingService.cs:79-82), so a BSM and a later CHG for the same bag can be applied out of order. Parsed ids are assigned at insert time, and consumers page by `afterId` (TAPI/Endpoints/ParsedMessageEndpoints.cs:22,30), so a lower id that commits late can be skipped [unconfirmed]. |
| 7 | CHANGED (by design) | Info | Security | The endpoints are still `AllowAnonymous` (ParsedMessageEndpoints.cs:40,68; TextMessageEndpoints.cs:59) but now run only with a valid `X-Tenant-Id` (TAPI/Tenancy/TenantHeaderMiddleware.cs:30-52; ITenantEndpoints.cs:13-25). This is the owner's decision. What remains: anyone who can reach the gateway (gateway appsettings.json routes `/api/textmessages` and `/api/parsedmessages`, lines 12-23) can post or acknowledge messages for a tenant by naming it. Tenant ids are short and guessable (`AYT`, `SAW`, src/Tenancy/Aero.Tenant.Migrations/Program.cs:43-44). The two different 404 details (TenantHeaderMiddleware.cs:41,50) also reveal which tenants exist. |
| 8 | FIXED | High | Best practice | The InMemory provider is referenced and the test project builds against the new split projects (TMPT/Infrastructure/ApiFactory.cs:76). The Testcontainers part has moved to 25. |
| 9 | FIXED | High | Security | Deactivate sets `user.Deactivate()`, revokes refresh tokens through `IRefreshTokenRevoker` and saves (UserEndpoints.cs:195-209). Reset-password also revokes (:228). |
| 10 | FIXED | High | Best practice | `DataSeedService` no longer calls `MigrateAsync`. Migrations run as a separate job that the AppHost waits for (src/Aspire/Aero.AppHost/AppHost.cs:94-107). Reference seeding still runs at every start but is idempotent (DataSeedService.cs:61,72,88). Dummy flights are seeded only in Development (SAPI/Program.cs:98-102). The new per-tenant seeding loop has its own problem; see N-1. |
| 11 | FIXED | High | Security | (a) Bags: `OwnedBy(scope)` on tag lookup and flight list (SAPI/Endpoints/DepartureBagEndpoints.cs:68,87). (b) Containers: every read and write goes through `OwnedBy(scope, DepartureFlightSet)`, and create checks that the caller may reach the flight (ContainerEndpoints.cs:69,82,90,112,131). (c) HHT assign/unassign are for airport operators only (HandheldTerminalEndpoints.cs:133,151). (d) Audit open to all roles: by design. (e) Dashboard counts are scoped (DashboardEndpoints.cs:41-44,56,60,119). Flights are scoped too (ArrivalFlightEndpoints.cs:109,131; DepartureFlightEndpoints.cs:123,145). The rule fails closed for unknown company types (SAPI/../Aero.Scanner.Domain/Security/CompanyScope.cs:53-58). |
| 12 | CHANGED | Medium | Bug | The handlers are still stubs: BCM/BUM/CHG/DEL throw `NotImplementedException` (e.g. SAPI/Services/BaggageMessagesHandlers/BaggageBcmMessageServiceHandler.cs:12), and BSM only logs (BaggageBsmMessageServiceHandler.cs:20-29). They are registered (InstallServices.cs:97-107) but nothing resolves them, and nothing in src/ reads `/api/parsedmessages` (only TAPI defines it). So no caller is misled any more, but the TextMessageParser-to-Scanner bag flow does not exist yet. Either wire a consumer or remove the registrations until it exists. |
| 13 | STILL OPEN [unconfirmed] | High | Bug | WEB/Services/AuthTokenHandler.cs is unchanged since the last report (no commits in the range). Refresh still has no single-flight lock, and `TryUpdateCookieAsync` swallows failures (:84-93), so a second refresh in the same circuit presents a revoked token. |
| 14 | STILL OPEN | High | Bug | TAPP/Parsers/Messages/Bsms/BsmParserBase.cs:16 `.F` is `Conditional`. `.I` is in the sequence (:17), but `BsmFields.Read` has no case for `InboundFlightElement` (BsmFields.cs:35-74). |

### Medium

| # | Status | Severity | Category | Evidence |
|---|---|---|---|---|
| 15 | STILL OPEN | Medium | Bug | Bool authorities: BsmFields.cs:23-25, set at :54,60,61; `SetAuthorities` at TAPP/Services/ParsedMessageFactory.cs:30. Values other than Y/N or A are lost. |
| 16 | STILL OPEN | Medium | Bug | BsmFields.cs:51 joins given name and surname, and the last `.P` line wins. |
| 17 | STILL OPEN | Medium | Bug | `AddBagTags` has no cap and uses `int.Parse` (BsmFields.cs:79-88). The only limit is the 4000-character message limit (TDOM/Consts.cs:7). |
| 18 | STILL OPEN | Medium | Bug | No trimming: exact `SequenceEqual` line matches (TDOM/Extensions/ParserExtensions.cs:87-90). |
| 19 | STILL OPEN | Medium | Bug | No `xmin` or row version (no match under src/TextMessageParser). A message is loaded (MessageProcessingService.cs:93) and saved later (:106). Stale recovery (:32-60) can reset it in between and another worker can claim it again. The `Processing` guard in `TextMessage.Complete` (TDOM/TextMessage.cs:78) only checks the in-memory copy. |
| 20 | STILL OPEN | Medium | Security | SHR/Aero.Shared.WebUtilities/Middlewares/ExceptionHandlingMiddleware.cs:51 `Detail = ex.Message`. It now also returns tenancy messages such as "Tenant 'X' has no 'SCANNER.ConnectionString' setting." (SAPI/Tenancy/ScannerTenantResolver.cs:14-15). |
| 21 | CHANGED | Medium | Bug | Fixed: `GetBagByTag` now includes the passenger and flight (DepartureBagEndpoints.cs:69). Still open: the tag lookup ignores `IsDeleted` and flight date and uses `FirstOrDefault` without an order (:70), so a recycled tag returns an arbitrary bag. User create still saves twice without a transaction (UserEndpoints.cs:135,140), and contract create does too (AirlineHandlingContractEndpoints.cs:142,147). |
| 22 | CHANGED | Medium | Bug | Fixed: the gateway catch-all `/api/{**remainder}` routes to scanner-api (src/Gateway/Aero.Gateway/appsettings.json:38-43), and the gateway and WebApp are in the AppHost (AppHost.cs:109-118). Still open: WEB/Services/DepartureBagApiClient.cs:12 calls `/api/bags?flightKey=`, but the API route is `/api/departure/bags?flightId=` (DepartureBagEndpoints.cs:14,81). ArrivalBagApiClient.cs:12 calls `/api/bags`, and no arrival bag endpoint exists. HhtApiClient.cs:49 calls `DELETE /api/hht/{id}` (not mapped; HandheldTerminalEndpoints.cs:20-58). HandlingContractApiClient.cs:67 calls `DELETE /api/handling-contracts/{id}`, which is not mapped: the `Deactivate` handler at AirlineHandlingContractEndpoints.cs:200-216 is dead and does nothing. Errors are still swallowed with `catch { return []; }` (ArrivalBagApiClient.cs:15, DepartureBagApiClient.cs:15, DashboardApiClient.cs:13, ContainerApiClient.cs:17, HandlingContractApiClient.cs:16,26,70,80). |
| 23 | STILL OPEN | Medium | Security | There is no login-specific throttle or lockout. The gateway has a per-IP sliding window of 300 requests a minute (src/Gateway/Aero.Gateway/Program.cs:14-28). The Blazor WebApp calls the gateway from the server, so all of its users share one bucket. The limit does not stop password guessing through the WebApp, and one busy WebApp can starve every other user [unconfirmed]. |
| 24 | STILL OPEN | Medium | Security | MOB/appsettings.json:4 `"ExitPassword": "1234"`, :2 empty `HhtName`; MOB/Platforms/Android/AndroidManifest.xml:3 `allowBackup="true"`. |
| 25 | CHANGED (worse for TMP, better for Scanner) | Medium | Best practice | The `Skip` attributes were removed from the PostgreSQL reproductions, and their bodies are empty, so they now pass without testing anything (see N-2). There is still no Testcontainers package. Scanner now has behaviour tests for `CompanyScope` and the real `OwnedBy` filters (tests/Aero.Scanner.Tests/CompanyScopeTests.cs, CompanyScopeQueryTests.cs:8-9). |
| 26 | STILL OPEN | Medium | Bug | SHR/Aero.Shared.Infrastructure/Interceptors/AuditInterceptor.cs:89 `SaveChangesAsync(CancellationToken.None)` after the business commit. |

### Previous report's NEW items

| # | Status | Severity | Category | Evidence |
|---|---|---|---|---|
| N1 | FIXED | High | Bug | The code is normalised before the duplicate check (CompanyEndpoints.cs:89). `Company.Create` uses named arguments (:95). The code cannot be changed on update (:112). |
| N2 | FIXED | High | Bug | `SetRolePermissionsCommandHandler` validates the codes, returns `Protected` for Admin and applies the difference (SHR/Aero.Shared.Application/Handlers/RolePermissions/SetRolePermissionsCommandHandler.cs:24-45). |
| N3 | STILL OPEN | Medium | Bug | Company `Deactivate` finds the company, calls only `SaveChangesAsync` and returns 204 (CompanyEndpoints.cs:121-130). |
| N4 | STILL OPEN | Medium | Bug | Initial users are seeded only when `!UserSet.AnyAsync()`, with two saves per user (DataSeedService.cs:170,189,192). The same pattern is in UserEndpoints.cs:135-140. |
| N5 | STILL OPEN | Low | Security | `ExtraClaims` are appended without checking for reserved names (SHR/Aero.Shared.Infrastructure/Services/JwtTokenService.cs:29-33). Company claims are a snapshot taken at login (LoginSession.cs:28-32). |
| N6 | STILL OPEN (accepted for dev) | Low | Security | SAPI/appsettings.Development.json has a dev JWT key and `Seed:InitialPassword`. The AppHost passes no `Jwt__Key` to scanner-api (AppHost.cs:102-107), so outside Development the API stops at InstallServices.cs:29-30, which is correct as long as deployment config supplies the key. |

### Low items from the old report

| Item | Status | Evidence |
|---|---|---|
| Dead code: ReportEndpoints, ScanEndpoints, ReconciliationEndpoints unmapped | STILL OPEN | Not mapped in SAPI/Program.cs:116-133. Add the contract `Deactivate` (AirlineHandlingContractEndpoints.cs:200-216) and the unused message handlers (12). |
| Sensitive data logging in DEBUG | STILL OPEN | SAPI/Program.cs:49-52; TINF/DependencyInjection.cs:32-35. |
| `Migratons` typo | FIXED | History table `references.MigrationHistory` (SAPI/Program.cs:39). |
| TMP has no health endpoints | STILL OPEN | `AddServiceDefaults` at TAPI/Program.cs:13 but no `MapDefaultEndpoints` (:30-42). |
| 4000-character limit checked after the full body is read | STILL OPEN | TAPI/Endpoints/TextMessageEndpoints.cs:22; no request size limit in TAPI/Program.cs. |
| No retention for TextMessages/errors/consumed rows | STILL OPEN | No cleanup job in TAPP/Services. |
| `ex is not OperationCanceledException` filters | STILL OPEN | MessageProcessingService.cs:108,135,178,208. An OCE that does not come from `stoppingToken` ends `ExecuteAsync`, which stops the host by default [unconfirmed]. Use `when (!stoppingToken.IsCancellationRequested)`. |
| Company create checks the raw code | FIXED | CompanyEndpoints.cs:89. |
| CLAUDE.md said Scanner.Api/WebApp fail to build | FIXED | The root CLAUDE.md no longer says so. |

## New findings

**N-1. Scanner.Api fails to start if any active tenant has no usable Scanner database.**
Severity: High. Category: Bug.
Evidence: SAPI/Program.cs:87-103 loops over every active tenant and calls `ScannerTenantResolver.ResolveAsync`. That method throws when the tenant has no `SCANNER.ConnectionString` (SAPI/Tenancy/ScannerTenantResolver.cs:14-15), and the loop has no filter and no try/catch. `TenantStore` drops disabled interfaces together with their settings (SHR/Aero.Shared.Infrastructure/Tenancy/TenantStore.cs:61), so disabling Scanner for one tenant, or adding a Flight-only tenant, stops the API for every tenant. One unreachable tenant database does the same, through the seeding queries. Scanner.Migrations skips such tenants (SMIG/Program.cs:49-53), and the TextMessageParser loop filters them (MessageProcessingService.cs:173), so Scanner.Api is the only host that does neither. A signed-in user of such a tenant gets a 500 with the exception text instead of a 404 (ScannerTenantMiddleware.cs:29, see 20).
Fix: filter tenants that have the setting, run each tenant's seed in try/catch with a logged error, and return 404 from the middleware when the setting is missing (as TenantHeaderMiddleware.cs:47-51 does). Better still, move reference seeding into Scanner.Migrations.

**N-2. TextMessageParser tests that pass without testing anything.**
Severity: Medium. Category: Best practice.
Evidence: TMPT/Processing/ProcessingTests.cs:14-18 and :64-68 are `[Fact]`s with empty bodies, and their display names still say "reproduction, skipped". The diff removed the `Skip` reason and left the bodies empty, so they are reported green. TMPT/Startup/StartupTests.cs:37-43 starts the host with the processing service and asserts nothing. With the fake store and InMemory, the claim and recovery queries throw and are caught and logged (MessageProcessingService.cs:208), so the test passes whatever the loop does. The guards at ProcessingTests.cs:20-49,70-78 are source-text checks, not behaviour tests. The tenancy tests (TMPT/Tenancy/TenantHeaderTests.cs:10-39) cover only a missing header, an unknown tenant and an unguarded path. The fake store has one tenant (TMPT/Infrastructure/ApiFactory.cs:93-106), so nothing checks that tenant A's request uses A's database, that a tenant without `TEXTPARSER.ConnectionString` gets 404, or that the loop visits each tenant.
Fix: put `Skip` back or delete the empty tests. Add a second fake tenant with its own InMemory database and assert isolation. Add a Testcontainers PostgreSQL fixture for the claim, recovery and processing paths.

**N-3. Airport admins cannot use handling contracts.**
Severity: Medium. Category: Bug.
Evidence: The group requires `ScannerPolicies.RamSupervisor` (SAPI/Endpoints/AirlineHandlingContractEndpoints.cs:20-21), which needs role RamSupervisor and company type HandlingAgent (InstallServices.cs:54-58). The comment above it (:18-19) says airport operators can use it too, and the handlers have an airport branch (`isHandlingAgent ? ... : request.HandlingCompanyCode`, :113). The WebApp page admits Admin (WEB/Components/Pages/HandlingContracts.razor:5), and its client turns the 403 into an empty list (WEB/Services/HandlingContractApiClient.cs:16). The code has not changed in this range (last commit 5022c1f). The previous reports missed it.
Fix: use `ScannerPolicies.AirportOrRamp`. The handlers already scope handling agents.

**N-4. TextMessageParser migrations may run before the tenants exist [unconfirmed].**
Severity: Medium. Category: Bug.
Evidence: src/Aspire/Aero.AppHost/AppHost.cs:41 `textmessageparser-migrations ... .WaitFor(tenantMigrations)`. `WaitFor` waits for the resource to be running, not to finish. Scanner uses `WaitForCompletion(tenantMigrations)` (:100). If the tenant catalog is not filled yet, TMIG/Program.cs:35-39 exits with 1. textmessageparser-api waits for that job to complete (AppHost.cs:49) and then never starts.
Fix: `.WaitForCompletion(tenantMigrations)`.

**N-5. Scanner requests without a tenant reach the endpoints.**
Severity: Low. Category: Bug.
Evidence: `ScannerTenantMiddleware` takes the tenant from the token claim. It reads the header only for `/api/auth` (SAPI/Tenancy/ScannerTenantMiddleware.cs:14-16), rejects a missing tenant only for login and refresh (:34-40), and lets everything else through (:42). A valid token without a `tenant` claim (`JwtTokenService.cs:26` adds it only when non-empty), or `/api/auth/logout` without the header, reaches the DbContext factory, which throws "No tenant has been resolved" (SAPI/Program.cs:35-36). The caller gets a 500 with that text. No other tenant's data is exposed, because the factory fails closed.
Fix: for authenticated requests without a tenant claim, return 401. For any `/api/auth` call without the header, return 400.

**N-6. The WebApp silently falls back to tenant `ayt`.**
Severity: Low. Category: Security.
Evidence: WEB/Program.cs:51 `builder.Configuration["Scanner:TenantId"] ?? "ayt"`, sent on every call (:56). A deployment for another airport that forgets the setting logs its users into the AYT database without any error.
Fix: require the setting outside Development and stop at startup when it is missing.

**N-7. Unhandled-error logs carry no tenant.**
Severity: Low. Category: Best practice.
Evidence: `ExceptionHandlingMiddleware` runs before the tenant middleware (TAPI/Program.cs:31,33; SAPI/Program.cs:105,108). The tenant scope is a `using var` inside the tenant middleware (TenantHeaderMiddleware.cs:54; ScannerTenantMiddleware.cs:30), so it is disposed before the exception is logged (ExceptionHandlingMiddleware.cs:24). The processing loop does the opposite: it repeats "Tenant {TenantId}:" in messages that are already inside the tenant scope (MessageProcessingService.cs:57,59,77,99,104 within the scope opened at :195). That duplication is harmless but noisy.
Fix: catch and log inside the tenant scope, or put the tenant id in `HttpContext.Items` and add it in the exception middleware. Drop the duplicated prefix.

**N-8. One slow tenant delays text message processing for all tenants.**
Severity: Low. Category: Performance.
Evidence: Tenants are processed one after another (MessageProcessingService.cs:175-176), and each waits for its whole batch (:79-82). The DbContext retry strategy allows 5 retries with up to 10 seconds between them (TINF/DependencyInjection.cs:26-30), so one tenant with a database outage adds close to a minute to every polling cycle for the others [unconfirmed].
Fix: run the tenants concurrently (one task per tenant, bounded), or give each tenant a time budget per cycle.

**N-9. Two implementations of the company rule, and file names with hidden characters.**
Severity: Low. Category: Maintainability.
Evidence: `CompanyScope` trims, compares ordinally and fails closed (SAPI/../Aero.Scanner.Domain/Security/CompanyScope.cs:35-58). Users, companies, HHT and contracts still use `HttpContextClaimsExtensions` (SAPI/Extensions/HttpContextClaimsExtensions‎.cs:7-19), which uses literal claim names, does not trim, and treats an empty code as a real code (UserEndpoints.cs:64,73,112,153; CompanyEndpoints.cs:60,73; HandheldTerminalEndpoints.cs:66,88). UserEndpoints compares company codes case-insensitively in one place (:116) and ordinally in others (:67,90,159). The file name `HttpContextClaimsExtensions‎.cs` contains a U+200E (left-to-right mark) before `.cs`, and `BaggageChgMessageServiceHandler .cs` contains a space. `ITenantContext` is registered twice (SAPI/Program.cs:64 and SHR/Aero.Shared.WebUtilities/DependencyInjections/TenantCatalogServiceCollectionExtensions.cs:31). Two rules for the same check will drift apart, which is how cross-company leaks start.
Fix: move the remaining endpoints to `CompanyScope`, delete the old helper, rename the two files and remove the duplicate registration.

**N-10. Ramp supervisors can change tenant-wide class mappings.**
Severity: Low. Category: Security.
Evidence: `/api/airline-class-maps` POST/PUT/DELETE use `AirportOrRamp` (SAPI/Endpoints/AirlineClassMapEndpoints.cs:16-38). Container types, container classes, resource status maps and system configs are operator-only (ContainerTypeEndpoints.cs:17, ContainerClassEndpoints.cs:17, ResourceStatusMapEndpoints.cs:17, SystemConfigurationEndpoints.cs:17). The class map is shared by every handling company in the tenant, so one company's supervisor can change another company's bag classes.
Fix: keep GET at `AirportOrRamp` and require `AirportOperator` for writes, unless the owner wants it open.

**N-11. The Scanner contract doc does not describe tenancy.**
Severity: Low. Category: Docs.
Evidence: docs/review/scanner-contract.md has no mention of `X-Tenant-Id` or the `tenant` claim. The API requires the header on `/api/auth/login` and `/api/auth/refresh` (ScannerTenantMiddleware.cs:15-16,34-40), and on all other calls the token claim decides the database. The WebApp depends on this (WEB/Program.cs:51-57; SessionPrincipalFactory.cs:19).
Fix: add a "Tenancy" section.

**N-12. The user list loads every user.**
Severity: Low. Category: Performance.
Evidence: `LoadDtosAsync` loads all users with their roles and then filters by company in memory (UserEndpoints.cs:75-91). A ramp supervisor's list costs as much as the full list. It also runs after every create and update (:142,190).
Fix: join `UserProfileSet` and filter on `CompanyCode` in the query when the caller is not the airport operator.
