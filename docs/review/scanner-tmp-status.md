# Status re-check: Scanner and TextMessageParser (old report: scanner-tmp.md, 2026-11-30)

> Update, 2026-12-02 (evening): **Finding 2 (no migrations) is FIXED** by `Aero.Scanner.Migrations` (46 tables; applied and idempotent on a real PostgreSQL 17; the API seeds and starts; login returns company claims). **N1 (company name and code swapped) is FIXED**, with the duplicate-check, bad-type and code-change problems on the same endpoints. **N2 (role-permission save) is FIXED** in Shared. The Scanner database, migrations and API, the gateway and the WebApp are now in the AppHost. Still open: TextMessageParser findings 4, 5, 7, 14; message handlers; cross-company access; company deactivate; user create atomicity.

Re-checked 2026-12-02 against the working tree (some Scanner/Shared edits are uncommitted). Static reading only; nothing was built or run. Runtime claims are marked **[unconfirmed]**.
Path shorthands: `SAPI/` = src/Scanner/Aero.Scanner.Api, `WEB/` = src/Scanner/Aero.Scanner.WebApp, `MOB/` = src/Scanner/Aero.Scanner.Mobile, `TMP/` = src/TextMessageParser/Aero.TextMessageParser.Api, `TMPT/` = tests/Aero.TextMessageParser.Api.Tests.

## Summary

- Part 1 (C1-C13, Scanner does not compile): 13 FIXED, 0 open. Scanner moved onto the Shared identity model; `ScannerUserProfile` plus `ILoginClaimsProvider` carry the company data.
- Part 2 findings 1-26: 4 FIXED (1, 3, 8, 9), 5 CHANGED (2, 10, 12, 21, 23), 17 STILL OPEN (4, 5, 6, 7, 11, 13-20, 22, 24, 25, 26), 0 CANNOT TELL (runtime-only parts are marked [unconfirmed] inside the entries).
- NEW problems: 6 (2 High, 2 Medium, 2 Low), listed at the end.
- No file under `TMP/` changed since the old review, so every TextMessageParser finding except 8 is unchanged. Finding 8 (test project) is fixed.
- Top 3 to do: (1) add a Scanner migrations project; today `MigrateAsync` has nothing to apply, so a fresh database has no tables and startup seeding fails (finding 2). (2) Fix the cheap TextMessageParser defects 4, 5, 14 and add authentication to all its endpoints (7). (3) Fix the swapped `Company.Create(request.Name, request.Code, ...)` arguments (N1) and the Shared `SetRolePermissionsCommandHandler`, which removes permissions and never adds them (N3).

## Part 1. Compile root causes (all FIXED)

| # | Status | Evidence now |
|---|---|---|
| C1 | FIXED | Old namespaces and the six `Extensions/References/*Configuration.cs` files deleted; identity types come from `Aero.Shared.Domain.Identity` (SAPI/Services/DataSeedService.cs:9-10). |
| C2 | FIXED | Design decision taken: adopt the Shared model. `ScannerUser` deleted (Domain/Aggregates/Users/ScannerUser.cs, uncommitted delete); new `ScannerUserProfile` (UserId, CompanyCode, DisplayName) in src/Scanner/Aero.Scanner.Domain/Aggregates/Users/ScannerUserProfile.cs. Roles/permissions now go through the Shared handlers (SAPI/Extensions/InstallServices.cs:81-92, SAPI/Endpoints/RoleEndpoints.cs). Permission create/update/delete endpoints removed. |
| C3 | FIXED | `IPasswordHasherService` is injected (SAPI/Endpoints/UserEndpoints.cs:109,131,216,223; DataSeedService.cs:17,187). |
| C4 | FIXED | User/Role/Permission audit types come from Shared (`Aero.Shared.Domain.Identity.Audits`, SAPI/Persistence/Configurations/Identity/IdentityConfigurations.cs:5); `SystemConfigurationLog` restored in src/Scanner/Aero.Scanner.Domain/Audits/SystemConfigurationLog.cs and used at SAPI/Persistence/AeroScanDataContext.cs:62. |
| C5 | FIXED | SAPI/Persistence/AeroScanDataContext.cs:12,75 import `...Persistence.Configuration` and apply the Shared audit configurations. |
| C6 | FIXED | SAPI/Validators and endpoints use `Aero.Shared.Contracts.*` (UserEndpoints.cs:10-11, RoleEndpoints.cs:7-8). |
| C7 | FIXED | SAPI/Program.cs:52-53,56 register `IDataStoreContext`, `DataStoreContext`, `ITenantContext`; `AddSharedAuth` at :59. |
| C8 | FIXED | Scanner's own AuditEndpoints.cs deleted; Program.cs:103-104 uses the Shared `MapAuthEndpoints`/`MapAuditEndpoints` (using at :14). |
| C9 | FIXED | SAPI/Aero.Scanner.Api.csproj:11-13 has JwtBearer and Bogus. |
| C10 | FIXED | AeroScanDataContext no longer declares RoleSet/PermissionSet/UserSet; it uses the base sets (UserEndpoints.cs:66, DataSeedService.cs:33). |
| C11 | FIXED | Contracts reference arrives through Scanner.Contracts/WebApp csproj (modified, solution builds per task context); WebApp code uses `Aero.Shared.Contracts.*` (WEB/Services/AuthApiClient.cs:1-2). |
| C12 | FIXED | Login contract is defined: `LoginResponse.Claims` dictionary (src/Shared/Aero.Shared.Contracts/Responses/LoginResponse.cs, +`Claims`); WebApp reads it in WEB/Services/SessionPrincipalFactory.cs:14-35. Documented in docs/review/scanner-contract.md. |
| C13 | FIXED | Duplicate `CreateUserRequest`/`UpdateUserRequest` removed from Scanner.Contracts; Scanner uses `ScannerCreateUserRequest`/`ScannerUpdateUserRequest` (UserEndpoints.cs:34,38). |

## Part 2. Findings

### Critical

| # | Status | Evidence / what is left |
|---|---|---|
| 1 | FIXED | `ScannerUser` and its bad cast are gone. Users are created with `User.Create(...)` then a profile row (UserEndpoints.cs:131-140; DataSeedService.cs:187-193). |
| 2 | CHANGED | Fixed: no `HasKey/ToTable` on a derived type any more (the User config is the Shared shape, IdentityConfigurations.cs:14-33); `UserRole` maps to `identity.UserRole` (:48); the history table typo is fixed (Program.cs:36 `__MigrationsHistory`). **Still open:** there is no Scanner migrations project (only src/Fids, src/Flight, src/Tenancy, src/TextMessageParser have one), yet `DataSeedService.cs:23` calls `MigrateAsync()` and then reads/writes tables. On an empty database `MigrateAsync` applies nothing and the first query fails. Fix: add `Aero.Scanner.Migrations` (as for the other services), including the `references`/`identity` schemas and the `citext` extension. |
| 3 | FIXED (code), no test | Token carries the company claims: `ScannerLoginClaimsProvider` (SAPI/Services/ScannerLoginClaimsProvider.cs:13-37) -> `LoginSession` (src/Shared/.../LoginSession.cs:27-32) -> `JwtTokenService` (`ExtraClaims`). Policies read `ScannerClaimTypes.CompanyType` (InstallServices.cs:49-75). Key/issuer/audience are the Shared `Jwt:*` values (InstallServices.cs:29-43; appsettings.json:9-13). WebApp unwraps `ApiResponse<LoginResponse>` (WEB/Services/AuthApiClient.cs:14-15; AuthTokenHandler.cs:69). Left: no integration test for login then a protected call (tests/Aero.Scanner.Tests has only NamespaceTests.cs); role claim mapping (`role` -> `ClaimTypes.Role`) depends on the JwtBearer default `MapInboundClaims` [unconfirmed]; Flight uses the same setup. |

### High

| # | Status | Evidence / what is left |
|---|---|---|
| 4 | STILL OPEN | TMP/Parsers/Elements/ElementU.cs:26 `parsedText[4].Span[0]` and :31 `parsedText[7].Span[2]` still run on possibly empty fields. File unchanged. |
| 5 | STILL OPEN | Field 4 of `.W` still stored unchecked: TMP/Parsers/Elements/BaggageWeightElement.cs:36 (`UncheckedWeight`), column `HasMaxLength(10)` at TMP/Persistence/Configurations/ParsedMessageConfiguration.cs:28; validator only checks field 4 when it is a unit (BaggageWeightElementValidator.cs:56). `FailureClassifier.cs:14` still treats `DbUpdateException` as transient. |
| 6 | STILL OPEN | TMP/Services/MessageProcessingService.cs:27 `RETURNING "Id"` without order; `Parallel.ForEachAsync` with `MaxParallelism` at :80-82. `afterId` cursor at TMP/Endpoints/ParsedMessageEndpoints.cs:21,29. |
| 7 | STILL OPEN | `AllowAnonymous` at ParsedMessageEndpoints.cs:39,67 and TextMessageEndpoints.cs:62; Program.cs has no authentication (lines 49-61). |
| 8 | FIXED | `Microsoft.EntityFrameworkCore.InMemory` is referenced again (TMPT csproj:16) and pinned at 11.0.0 (Directory.Packages.props:38). Per the task context all five test projects pass. Left: the Testcontainers recommendation (see 25). |
| 9 | FIXED | `Deactivate` calls `user.Deactivate()`, saves, revokes refresh tokens (UserEndpoints.cs:195-209, 232-235). Login and refresh already filter on `IsActive` (Shared LoginCommandHandler.cs:19, RefreshTokenCommandHandler.cs:21). Left: see N6 (access token stays valid up to 15 minutes), no test. |
| 10 | CHANGED | Fixed: initial users only when `Seed:InitialPassword` is set (DataSeedService.cs:162-169); the password lives only in appsettings.Development.json; dummy flights only in Development (Program.cs:85-89). Left: `MigrateAsync` and reference-data seeding still run on every start in every environment (Program.cs:78-83); migrations should be a separate job. |
| 11 | STILL OPEN | (a) DepartureBagEndpoints.cs:13 group is `RequireAuthorization()` only; no company filter in `GetBagByTag`/`GetBagsForFlight`. (b) ContainerEndpoints.cs:16-17 reads need only authentication; create group is AirportOrRamp (:30-31) with no flight-ownership check. (c) HandheldTerminalEndpoints.cs:131-158: Assign/Unassign are guarded by `IsAirportOperator()` at :133,151 (the old "supervisor can take a terminal" is no longer possible there); update/others not re-read. (d) The audit read is now the Shared endpoint with policy AnyRole (docs/review/scanner-contract.md "Audit"), so any role still reads the audit snapshots of any entity, now including User rows. (e) DashboardEndpoints.cs:22-34 counts all companies for ramp supervisors. Part (c) is CHANGED; the rest is open. |
| 12 | CHANGED | Fixed: all five handlers are scoped (InstallServices.cs:97-107); CHG now has its own request type `TextMessageDepartureBagChgRequest`, so the duplicate registration is gone; `BaggageEndPoint` deleted. Left: BCM/BUM/CHG/DEL still `throw new NotImplementedException()` (Services/BaggageMessagesHandlers/*.cs:10-12), and BSM only logs warnings and returns success (BaggageBsmMessageServiceHandler.cs:20-30), so a caller still believes bags were stored. Fail explicitly or do not register until implemented. |
| 13 | STILL OPEN [unconfirmed at runtime] | WEB/Services/AuthTokenHandler.cs:16-38 and :56-95 unchanged in design: refresh reads the cookie principal and `HttpContext.Items`, `TryUpdateCookieAsync` swallows failures (:85-93), no per-session store or single-flight lock; the API revokes the old refresh token on use (contract doc). A second refresh in the same circuit presents a revoked token. |
| 14 | STILL OPEN | TMP/Parsers/Messages/Bsms/BsmParserBase.cs:16 `.F` is `Conditional`, `.I` is parsed but never mapped (`BsmFields.Read`, BsmFields.cs:30-76 has no case for the inbound element). |

### Medium

| # | Status | Evidence / what is left |
|---|---|---|
| 15 | STILL OPEN | BsmFields.cs:23-25 `bool AuthorityToLoad/AuthorityToTransport/BagTagStatus`; set `== 'Y'`/`== 'A'` at :55,59,60; `ParsedMessageFactory.SetAuthorities` at ParsedMessageFactory.cs:29. |
| 16 | STILL OPEN | BsmFields.cs:50-51 still `$"{p.PassengerGivenName} {p.PassengerSurname}"`, last `.P` wins. |
| 17 | STILL OPEN | BsmFields.cs:79-88 `AddBagTags` has no cap; 4000 char limit only (Contracts/Consts.cs:7). |
| 18 | STILL OPEN | TMP/Extensions/ParserExtensions.cs:31-97 no trimming (`lineSpan.SequenceEqual(...)` exact matches at :84-88). |
| 19 | STILL OPEN | No `xmin`/row version anywhere under TMP; recovery logic in MessageProcessingService.cs unchanged. |
| 20 | STILL OPEN | src/Shared/Aero.Shared.WebUtilities/Middlewares/ExceptionHandlingMiddleware.cs:51 `Detail = ex.Message` (used by Scanner.Api Program.cs:92, TMP Program.cs:50). |
| 21 | CHANGED | Fixed: the per-item queries in Role/User endpoints are gone (rewritten on Shared handlers; `ValidateRoles` is one `Contains` query, UserEndpoints.cs:248). Still open: `GetBagByTag` has no `Include` and `ToDto` dereferences `FlightPassenger.Flight` (DepartureBagEndpoints.cs:~56-62, 214-226); tag lookup ignores `IsDeleted`/flight date; user create still saves twice without a transaction (UserEndpoints.cs:135,140); contract create saves twice (AirlineHandlingContractEndpoints.cs:142,147). |
| 22 | STILL OPEN | WEB/Services/DepartureBagApiClient.cs:12 still calls `/api/bags?flightKey=` (API route is `/api/departure/bags?flightId=`), `catch { return []; }` at :15-18; same swallow pattern in ArrivalBagApiClient.cs:15, DepartureFlightApiClient.cs:18, DashboardApiClient.cs:13, HandlingContractApiClient.cs:16,26,70,80. Gateway (outside scope, [unconfirmed]): src/Gateway/Aero.Gateway/appsettings.json:30-40 still routes only `/api/scanner/**` and `/api/baggagemessages` and names `ScannerPolicy`/`SharedPolicy`, while Gateway/Program.cs:74-98 defines `ScannerJwt`/`FlightJwt`/`FidsJwt`. The WebApp calls `/api/auth/login`, `/api/users` etc. through `https+http://api-gateway` (WEB/Program.cs:52), and the AppHost starts neither. |
| 23 | CHANGED | Fixed: login form is bound as `IFormCollection` with `UseAntiforgery` (WEB/Program.cs:137) and a token in Login.razor:56 (antiforgery enforcement by binding is [unconfirmed]); `SafeLocalUrl` rejects `//host`, `/\host`, control chars (AuthEndpoints.cs:73-79) and `Results.LocalRedirect` is used; sign-out is POST with token (AuthEndpoints.cs:43; MainLayout.razor:232-233,267-268). Left: no rate limit or lockout on login (Scanner.Api has no limiter; Shared login handler unchanged). |
| 24 | STILL OPEN | MOB/appsettings.json:4 `"ExitPassword": "1234"`; `HhtName` empty (:2); AndroidManifest.xml:3 `allowBackup="true"`. Nothing else re-checked in MOB (no changes in git status). |
| 25 | STILL OPEN | TMPT: Bug 8/9 tests still `Skip = "Needs PostgreSQL"` (Processing/ProcessingTests.cs:14,64; Startup/StartupTests.cs:38); no Testcontainers package in Directory.Packages.props. Scanner: only tests/Aero.Scanner.Tests/NamespaceTests.cs. New: tests/Aero.Architecture.Tests covers layering. |
| 26 | STILL OPEN | src/Shared/Aero.Shared.Infrastructure/Interceptors/AuditInterceptor.cs:72-97 `SavedChangesAsync` still calls `SaveChangesAsync(CancellationToken.None)` after the business commit. Now also used by Scanner.Api (Program.cs:24,44). |

### Low items

| Item | Status |
|---|---|
| Dead code: ReportEndpoints.cs, ScanEndpoints.cs, ReconciliationEndpoints.cs still present and unmapped (Program.cs:103-119 does not map them); `BagTagNumber` Luhn mismatch not re-checked | STILL OPEN |
| Sensitive data logging in DEBUG | STILL OPEN (SAPI/Program.cs:48, TMP/Program.cs:45) |
| `Migratons` typo | FIXED (SAPI/Program.cs:36) |
| TMP has no health endpoints | STILL OPEN (TMP/Program.cs has no `MapDefaultEndpoints`) |
| 4000 char limit after full body read, no request size limit | STILL OPEN |
| No retention for TextMessages/errors/consumed rows | STILL OPEN |
| `OperationCanceledException` filter on `ex is not OperationCanceledException` | STILL OPEN (MessageProcessingService.cs:109,136,183 unchanged) |
| Company create checks raw code | STILL OPEN, and worse, see N1 (CompanyEndpoints.cs:82-86) |
| Dashboard.razor relies on swallowed client errors | STILL OPEN (client pattern unchanged, see 22) |

## NEW problems (code changed since 2026-11-30, or missed before)

| # | Severity | Evidence | Problem / fix direction |
|---|---|---|---|
| N1 | High | SAPI/Endpoints/CompanyEndpoints.cs:86 `Company.Create(request.Name, request.Code, type)` and :101 `company.Update(request.Name, request.Code, type)`; signature is `Create(code, name, type)` (Domain/Aggregates/Companies/Company.cs:14,29); request is `(Code, Name, Type)` (Contracts/Requests/CompanyRequests.cs:3-6) | Code and name are swapped: creating "CELEBI"/"Celebi Ground" stores the code as `CELEBI GROUND` upper-cased. The duplicate check at :82 uses the raw `request.Code`. Pre-existing, not in the old report, but it breaks the company-scoped flow that users and claims now depend on. Swap the arguments, check the duplicate on the normalised code, add a test. |
| N2 | High | src/Shared/Aero.Shared.Application/Handlers/RolePermissions/SetRolePermissionsCommandHandler.cs:19-25 (add loop commented out); RoleEndpoints.cs PUT `/api/roles/{name}/permissions` uses it | `PUT /api/roles/{name}/permissions` deletes all permissions of the role and adds none (also documented in scanner-contract.md). The Roles page therefore wipes permissions on save. For `Admin` the handler throws `InvalidOperationException` (:14-15), which the middleware turns into a 500 with the message (see 20) instead of a 409. Also affects Flight. Fix: restore the add loop with validation, return a typed result for `Admin`. |
| N3 | Medium | SAPI/Endpoints/CompanyEndpoints.cs:107-113 | `Deactivate` finds the company and only calls `SaveChangesAsync`, then returns 204: same bug as old finding 9, for companies. |
| N4 | Medium | SAPI/Services/DataSeedService.cs:171-194 | Initial users are created only `if (!UserSet.AnyAsync())`, and each user is saved before its profile (two `SaveChanges`). A crash between them leaves a user without a profile that is never repaired on the next start, and that user is denied by every company policy. Seed profile-less users on later starts, or use one transaction (the user id is needed, so use `ExecutionStrategy` + transaction). Same two-step pattern in UserEndpoints.cs:135-140. |
| N5 | Low | ScannerLoginClaimsProvider.cs:13-37; JwtTokenService (`ExtraClaims`) | Company claims are a snapshot taken at login/refresh: a company or role change, or a deactivation, applies only after the access token expires (15 minutes, appsettings.json:12). `ExtraClaims` are appended without checking reserved names (`role`, `sub`, `tenant`), so a provider could add a second `role` claim; reject reserved types in `LoginSession`. |
| N6 | Low | SAPI/appsettings.Development.json:8-13 | Committed dev signing key and `Seed:InitialPassword` ("Admin@12345"). Acceptable for local development only; make sure no shared or deployed environment runs with `ASPNETCORE_ENVIRONMENT=Development`. Outside Development, startup fails without `Jwt:Key` (InstallServices.cs:29-30), which is the right behaviour but must be supplied in deployment config. |

Documentation: CLAUDE.md:23-24 still says Scanner.Api and Scanner.WebApp "are known to fail (unfinished move to Shared)"; that is no longer true and should be updated.
