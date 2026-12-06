# Status re-check: Scanner and TextMessageParser, 2026-12-03, fourth run

> Historical: written on 2026-12-03, before Scanner.Api was split into Application and Infrastructure projects (commit 8953152). Paths, line numbers and the startup seeding it describes for Scanner may be out of date.

Checked on 2026-12-03 against HEAD c189252 plus the uncommitted and untracked work in the working tree (`git status --short`: among others TAPI/Program.cs, TAPI/Tenancy/*, the untracked TAPI/Auth/ClientTokenHandler.cs, SHR ClientAppManager, the Scanner.Api and WebApp csproj files, the deleted WebApp `wwwroot/app.gen.css`). The previous status report was written against c68ec97. I read every old finding against the current files, and I read `git diff c68ec97` for src/Scanner, src/TextMessageParser, src/Shared, the AppHost, the gateway, the tenant migrations and the two test projects. I only read the code. Nothing was built, run or tested, and I did not run `has-pending-model-changes`. Anything that depends on runtime behaviour is marked **[unconfirmed]**.

Path shorthands: `SAPI/` = src/Scanner/Aero.Scanner.Api, `SDOM/` = src/Scanner/Aero.Scanner.Domain, `WEB/` = src/Scanner/Aero.Scanner.WebApp, `MOB/` = src/Scanner/Aero.Scanner.Mobile, `SMIG/` = src/Scanner/Aero.Scanner.Migrations, `TAPI/` = src/TextMessageParser/Aero.TextMessageParser.Api, `TAPP/` = ...TextMessageParser.Application, `TDOM/` = ...TextMessageParser.Domain, `TINF/` = ...TextMessageParser.Infrastructure, `TMIG/` = ...TextMessageParser.Migrations, `TMPT/` = tests/Aero.TextMessageParser.Api.Tests, `STST/` = tests/Aero.Scanner.Tests, `SHR/` = src/Shared, `TEN/` = src/Tenancy/Aero.Tenant.Migrations.

Decisions by the owner, not counted as problems: the Shared audit endpoint is open to all Scanner roles; any client app of a tenant may get a TextMessageParser token (no per-client restriction yet); secrets for external client apps are generated and inserted by hand.

## Summary

- C1-C13 (Scanner did not compile): 13 FIXED, unchanged.
- Findings 1-26: 8 FIXED (1, 2, 3, 7, 8, 9, 10, 11), 4 CHANGED (12, 21, 22, 25), 14 STILL OPEN (4, 5, 6, 13, 14, 15, 16, 17, 18, 19, 20, 23, 24, 26).
- N1-N6 (second report): 2 FIXED (N1, N2), 4 STILL OPEN (N3, N4, N5, N6).
- Low items from the old report (9): 3 FIXED, 6 STILL OPEN.
- N-1 to N-12 (previous report): 1 FIXED (N-6), 2 CHANGED (N-2, N-9), 9 STILL OPEN.
- All old items together (66): 27 FIXED, 6 CHANGED, 33 STILL OPEN, 0 CANNOT TELL.
- NEW: 8 (1 Medium, 6 Low, 1 Info), N-13 to N-20.

The new TextMessageParser token flow is sound on the tenancy side. The tenant comes only from the signed `tenant` claim (TAPI/Tenancy/TenantHeaderMiddleware.cs:38-48), a header that names another tenant gets 403 (:41-46), and the header is read only on the anonymous token endpoint (:49-52). `UseAuthentication` runs before the tenant middleware and `UseAuthorization` after it (TAPI/Program.cs:69-71), so an anonymous call to a protected endpoint is passed on (:53-56) and answered with 401 by authorization. The token is signed with the service's own key, issuer and audience (TAPI/Program.cs:36-54; AppHost.cs:55), so a Scanner or Flight token is not accepted. The background loop does not depend on a request: it sets the tenant on its own scope (TAPP/Services/MessageProcessingService.cs:21-26) and the DbContext fails closed without one (TINF/DependencyInjection.cs:23-24). A token for tenant A therefore cannot reach tenant B's database.

The REVIEW-REPORT says `DELETE /api/handling-contracts/{id}` is fixed. The route is mapped now, but the handler still changes nothing and returns 204 (N-13).

**Top 3 to do**

1. N-1: Scanner.Api startup seeds every active tenant and throws if any one of them has no `SCANNER.ConnectionString` or an unreachable database, so the whole API does not start (SAPI/Program.cs:87-103, SAPI/Tenancy/ScannerTenantResolver.cs:15). Skip tenants without the setting and catch per tenant, or move seeding into Scanner.Migrations.
2. Handling contracts and the WebApp calls (N-13, N-3, 22): the newly mapped DELETE does not deactivate anything, airport admins get 403 on the whole group, `/api/bags` and `DELETE /api/hht/{id}` do not exist, and the WebApp clients swallow these errors.
3. TextMessageParser parser defects 4, 5 and 14: `.U` with an empty class or flight field throws `IndexOutOfRangeException`, `.W` field 4 is stored unchecked into a 10-character column and then retried as transient, `.F` is only conditional and `.I` is parsed but never mapped. All three fixes are small.

## C1-C13. Compile root causes (all FIXED)

| # | Status | Evidence |
|---|---|---|
| C1-C13 | FIXED | Unchanged since the last report. The Scanner.Api csproj now also references Scanner.Domain directly (SAPI/Aero.Scanner.Api.csproj:27), and Scanner.Contracts no longer references Domain (it has its own enums, src/Scanner/Aero.Scanner.Contracts/Enums). WEB still references only Shared.Contracts and Scanner.Contracts. |

## Findings 1-26

### Critical

| # | Status | Severity | Category | Evidence |
|---|---|---|---|---|
| 1 | FIXED | Critical | Bug | Users are created with `User.Create` and get a profile (SAPI/Endpoints/UserEndpoints.cs:134-140). |
| 2 | FIXED | Critical | Bug | Scanner.Migrations exists and the AppHost waits for it (AppHost.cs:103-116). Snapshot consistency [unconfirmed]. |
| 3 | FIXED | Critical | Security | Tenant claim from `LoginSession` (SHR/Aero.Shared.Application/Handlers/Logins/LoginSession.cs:40) through `JwtTokenService.cs:26-27`; policies at SAPI/Extensions/InstallServices.cs:54-75. Still no integration test that logs in and then makes a protected call. |

### High

| # | Status | Severity | Category | Evidence |
|---|---|---|---|---|
| 4 | STILL OPEN | High | Bug | TDOM/Elements/ElementU.cs:24 `parsedText[4].Span[0]` and :29 `parsedText[7].Span[2]`; the validator skips empty fields (TDOM/Elements/Validators/ElementUValidator.cs:18), so an empty field throws. |
| 5 | STILL OPEN | High | Bug | Non-unit field 4 goes to `UncheckedWeight` (TDOM/Elements/BaggageWeightElement.cs:34), a `HasMaxLength(10)` column (TINF/Persistence/Configurations/ParsedMessageConfiguration.cs:28); the validator checks field 4 only when it is a unit (BaggageWeightElementValidator.cs:55). `DbUpdateException` is transient (TAPP/Services/FailureClassifier.cs:14), so the message is retried until the attempt limit. |
| 6 | STILL OPEN | High | Bug | The claim is ordered (TINF/Persistence/TextMessageParserDbContext.cs:25) but the batch runs in `Parallel.ForEachAsync` (MessageProcessingService.cs:79-82), so a BSM and a later CHG for the same bag can be applied out of order. Consumers page by `afterId` (TAPI/Endpoints/ParsedMessageEndpoints.cs:30), so a lower id that commits late can be skipped [unconfirmed]. |
| 7 | FIXED | Info | Security | Every message endpoint now requires a client token: the group has `RequireAuthorization()` (TAPI/Tenancy/ITenantEndpoints.cs:15) and the three `AllowAnonymous` calls are gone (ParsedMessageEndpoints.cs, TextMessageEndpoints.cs). Left over: the anonymous token endpoint still answers with two different 404 details (TenantHeaderMiddleware.cs:70 "not found" and :78 "does not use the text message parser"), which tells a caller which tenants exist. Small; use one message. |
| 8 | FIXED | High | Best practice | InMemory provider used by the test factory (TMPT/Infrastructure/ApiFactory.cs:48). The Testcontainers part is tracked under 25. |
| 9 | FIXED | High | Security | Deactivate sets `user.Deactivate()`, revokes refresh tokens and saves (UserEndpoints.cs:205-207); reset-password revokes too (:228). |
| 10 | FIXED | High | Best practice | No `MigrateAsync` in the API. Dummy flights are seeded only in Development (SAPI/Program.cs:98-102) and now only into an empty database (SAPI/Services/DataSeedFakerService.cs:150-151), which removes the duplicate-key failure. The per-tenant seeding loop is N-1. |
| 11 | FIXED | High | Security | `OwnedBy(scope)` on bags, containers, flights and dashboard is unchanged (e.g. DepartureBagEndpoints.cs:69,88). Audit open to all roles: by design. |
| 12 | CHANGED | Medium | Bug | Handlers are still stubs (SAPI/Services/BaggageMessagesHandlers/*; the CHG file name no longer has a space). Nothing in src/ reads `/api/parsedmessages`. A Scanner consumer would now also need a client app and a token, and only `Aero.Fids` is seeded (TEN/Program.cs:45-62), so the bag flow is further from working. Wire a consumer or remove the registrations. |
| 13 | STILL OPEN [unconfirmed] | High | Bug | WEB/Services/AuthTokenHandler.cs now sends the tenant on refresh (:29,64) but still has no single-flight lock, and refresh and cookie update swallow failures (:79-82, :85-95). Two refreshes in one circuit can present a revoked token. |
| 14 | STILL OPEN | High | Bug | TAPP/Parsers/Messages/Bsms/BsmParserBase.cs:16 `.F` is `Conditional`; `.I` is in the sequence (:17), but `BsmFields.Read` has no `InboundFlightElement` case (BsmFields.cs:35-74). |

### Medium

| # | Status | Severity | Category | Evidence |
|---|---|---|---|---|
| 15 | STILL OPEN | Medium | Bug | Authorities stored as bools (BsmFields.cs:23-25, set at :54,60,61). Values other than Y/N or A are lost. |
| 16 | STILL OPEN | Medium | Bug | BsmFields.cs:51 joins given name and surname; the last `.P` line wins. |
| 17 | STILL OPEN | Medium | Bug | `AddBagTags` has no cap and uses `int.Parse` (BsmFields.cs:79-88). |
| 18 | STILL OPEN | Medium | Bug | Exact `SequenceEqual` line matches, no trimming (TDOM/Extensions/ParserExtensions.cs:87-90). |
| 19 | STILL OPEN | Medium | Bug | No `xmin` or row version under src/TextMessageParser. Loaded at MessageProcessingService.cs:93, saved at :106; stale recovery (:48-54) can reset it in between. The guard in `TextMessage.Complete` (TDOM/TextMessage.cs:80) only checks the in-memory copy. |
| 20 | STILL OPEN | Medium | Security | SHR/Aero.Shared.WebUtilities/Middlewares/ExceptionHandlingMiddleware.cs:49 `Detail = ex.Message`, including tenancy messages such as SAPI/Tenancy/ScannerTenantResolver.cs:15. |
| 21 | CHANGED | Medium | Bug | Still open: tag lookup ignores `IsDeleted` and flight date and uses `FirstOrDefaultAsync` without an order (DepartureBagEndpoints.cs:71). User create saves twice (UserEndpoints.cs:135,140), contract create too (AirlineHandlingContractEndpoints.cs:147,152). |
| 22 | CHANGED | Medium | Bug | Fixed since last run: `DELETE /api/handling-contracts/{id}` is mapped (AirlineHandlingContractEndpoints.cs:46), but see N-13. Still open: WEB/Services/DepartureBagApiClient.cs:12 calls `/api/bags?flightKey=`, the API route is `/api/departure/bags?flightId=` (DepartureBagEndpoints.cs:15,77). ArrivalBagApiClient.cs:12 calls `/api/bags`; no arrival bag endpoint exists. HhtApiClient.cs:49 calls `DELETE /api/hht/{id}`, not mapped (HandheldTerminalEndpoints.cs:20-54). Errors still swallowed (ArrivalBagApiClient.cs:15, DepartureBagApiClient.cs:15, DashboardApiClient.cs:13, ContainerApiClient.cs:17, HandlingContractApiClient.cs:16,26,70,80). |
| 23 | STILL OPEN | Medium | Security | No login lockout; only the gateway per-IP window of 300 a minute (src/Gateway/Aero.Gateway/Program.cs:15-21). The WebApp calls from the server, so all its users share one bucket [unconfirmed]. The new TMP token route uses the same policy (gateway appsettings.json:24-29); see N-15. |
| 24 | STILL OPEN | Medium | Security | MOB/appsettings.json:4 `"ExitPassword": "1234"`, :2 empty `HhtName`; MOB/Platforms/Android/AndroidManifest.xml:3 `allowBackup="true"`. |
| 25 | CHANGED | Medium | Best practice | Still no Testcontainers package in either test project; the empty PostgreSQL "reproductions" still pass (N-2). Scanner gained a real behaviour test for the enum copies (STST/EnumMappingsTests.cs:20-35), which compares names and values both ways through a dictionary equality. |
| 26 | STILL OPEN | Medium | Bug | SHR/Aero.Shared.Infrastructure/Interceptors/AuditInterceptor.cs:89 `SaveChangesAsync(CancellationToken.None)` after the business commit. |

### N1-N6 (second report)

| # | Status | Severity | Category | Evidence |
|---|---|---|---|---|
| N1 | FIXED | High | Bug | Unchanged; code normalised and locked on update (CompanyEndpoints.cs). |
| N2 | FIXED | High | Bug | Unchanged (SHR/.../SetRolePermissionsCommandHandler.cs). |
| N3 | STILL OPEN | Medium | Bug | Company `Deactivate` loads the company, calls only `SaveChangesAsync` and returns 204 (SAPI/Endpoints/CompanyEndpoints.cs:121-130). The contract handler has the same defect (N-13). |
| N4 | STILL OPEN | Medium | Bug | Initial users only when `!UserSet.AnyAsync()`, two saves per user (SAPI/Services/DataSeedService.cs:170,189,192); same in UserEndpoints.cs:135,140. |
| N5 | STILL OPEN | Low | Security | `ExtraClaims` appended without a reserved-name check (SHR/Aero.Shared.Infrastructure/Services/JwtTokenService.cs:29-33). TAPI now also uses it for `client_id` (TAPI/Auth/ClientTokenHandler.cs:43), which is harmless. |
| N6 | STILL OPEN (accepted for dev) | Low | Security | The AppHost passes no `Jwt__Key` to scanner-api (AppHost.cs:111-116); outside Development the API stops at InstallServices.cs:29-30, which is correct if deployment supplies the key. |

### Low items from the old report

| Item | Status | Evidence |
|---|---|---|
| Dead code: ReportEndpoints, ScanEndpoints, ReconciliationEndpoints unmapped | STILL OPEN | Files exist in SAPI/Endpoints, not mapped in SAPI/Program.cs:116-133. Message handler stubs (12) also unused. |
| Sensitive data logging in DEBUG | STILL OPEN | SAPI/Program.cs:49-52; TINF/DependencyInjection.cs:32-35. |
| `Migratons` typo | FIXED | `MigrationHistory` in `references` (SAPI/Program.cs:39). |
| TMP has no health endpoints | STILL OPEN | `AddServiceDefaults` at TAPI/Program.cs:24, no `MapDefaultEndpoints` (:65-83). |
| 4000-character limit checked after the full body is read | STILL OPEN | TAPI/Endpoints/TextMessageEndpoints.cs:22; no request size limit in TAPI/Program.cs. The endpoint now needs a token, which lowers the exposure. |
| No retention for TextMessages/errors/consumed rows | STILL OPEN | No cleanup job in TAPP/Services. |
| `ex is not OperationCanceledException` filters | STILL OPEN | MessageProcessingService.cs:108,135,178,208. Use `when (!stoppingToken.IsCancellationRequested)`. |
| Company create checks the raw code | FIXED | Unchanged. |
| CLAUDE.md said Scanner.Api/WebApp fail to build | FIXED | Unchanged. |

### N-1 to N-12 (previous report)

| # | Status | Severity | Category | Evidence |
|---|---|---|---|---|
| N-1 | STILL OPEN | High | Bug | SAPI/Program.cs:87-103 loops over every active tenant with no filter and no try/catch; `ScannerTenantResolver.ResolveAsync` throws when the tenant has no Scanner connection string (SAPI/Tenancy/ScannerTenantResolver.cs:58-59). One Flight-only tenant or one unreachable database stops the API for all tenants. |
| N-2 | CHANGED | Medium | Best practice | Better: TMPT/Tenancy/TenantHeaderTests.cs:114-208 now has 8 behaviour tests for the token flow (no token 401, valid secret opens the endpoints, wrong secret 401, missing or unknown tenant on the token request, header naming another tenant 403). Still open: the empty "reproduction, skipped" facts at TMPT/Processing/ProcessingTests.cs:14-18 and :64-68 pass without testing anything; StartupTests.cs:37-43 asserts nothing. The fake store has one tenant (ApiFactory.cs:88-101), so nothing checks that two valid tenants get different databases, and nothing tests an expired token, a token signed with another key, or a token without a `tenant` claim. |
| N-3 | STILL OPEN | Medium | Bug | The group requires `ScannerPolicies.RamSupervisor` (AirlineHandlingContractEndpoints.cs:20-21), which needs role RamSupervisor and a HandlingAgent company (InstallServices.cs:54-58). The comment at :18-19 and the airport branch at :118 say airport operators should get in. The page admits Admin (WEB/Components/Pages/HandlingContracts.razor:5); the client turns the 403 into an empty list (HandlingContractApiClient.cs:16). |
| N-4 | STILL OPEN [unconfirmed] | Medium | Bug | `textmessageparser-migrations ... .WaitFor(tenantMigrations)` (AppHost.cs:48) waits for "running", not for completion; Scanner, Flight and FIDS use `WaitForCompletion` (:68,89,109). If the catalog is not filled yet, TMIG exits with an error and textmessageparser-api (:57) never starts. |
| N-5 | STILL OPEN | Low | Bug | SAPI/Tenancy/ScannerTenantMiddleware.cs:14-16 reads the header only for `/api/auth`, rejects a missing tenant only for login and refresh (:34-40) and passes everything else (:42). A token without a `tenant` claim reaches the DbContext factory, which throws (SAPI/Program.cs:35-36), and the caller gets a 500 with that text. Fails closed. |
| N-6 | FIXED | Low | Security | The fixed `Scanner:TenantId`/`"ayt"` fallback is gone (WEB/Program.cs:51-52, WEB/appsettings.json). The login form asks for the airport (WEB/Components/Pages/Login.razor:58-67), it is sent in `X-Tenant-Id` on login, refresh and logout (WEB/Services/AuthApiClient.cs:10; AuthTokenHandler.cs:64; WEB/EndPoints/AuthEndpoints.cs:58) and kept in the cookie (SessionPrincipalFactory.cs:31). See N-14 for one gap. |
| N-7 | STILL OPEN | Low | Best practice | `ExceptionHandlingMiddleware` runs before the tenant middleware (TAPI/Program.cs:67,70; SAPI/Program.cs:105,108), and the tenant log scope is a `using var` inside it (TenantHeaderMiddleware.cs:82; ScannerTenantMiddleware.cs:30), so unhandled-error logs carry no tenant. The loop still repeats "Tenant {TenantId}:" inside the tenant scope (MessageProcessingService.cs:57,59,77,99,104; scope at :195). |
| N-8 | STILL OPEN [unconfirmed] | Low | Performance | Tenants processed one after another (MessageProcessingService.cs:175-176) with 5 retries of up to 10 s each (TINF/DependencyInjection.cs:26-30), so one tenant with a database outage delays all others. |
| N-9 | CHANGED | Low | Maintainability | Fixed: the U+200E in `HttpContextClaimsExtensions.cs` and the space in `BaggageChgMessageServiceHandler.cs` are gone. Still open: two company rules (`CompanyScope` in SDOM/Security/CompanyScope.cs vs SAPI/Extensions/HttpContextClaimsExtensions.cs:7-19, which uses literal claim names and treats an empty code as a code), and `ITenantContext` registered twice (SAPI/Program.cs:64 and SHR/Aero.Shared.WebUtilities/DependencyInjections/TenantCatalogServiceCollectionExtensions.cs:38). New, uncommitted: SAPI/Aero.Scanner.Api.csproj:10-12 adds `<None Include="Extensions\HttpContextClaimsExtensions.cs" />`, a Visual Studio leftover from the rename that lists the file twice in the project. Remove it. |
| N-10 | STILL OPEN | Low | Security | `/api/airline-class-maps` POST/PUT/DELETE use `AirportOrRamp` (SAPI/Endpoints/AirlineClassMapEndpoints.cs:16-38), while container types and classes, status maps and system configs are operator-only (ContainerTypeEndpoints.cs:17, ContainerClassEndpoints.cs:17, ResourceStatusMapEndpoints.cs:17, SystemConfigurationEndpoints.cs:17). One company's supervisor can change tenant-wide class mappings. |
| N-11 | STILL OPEN | Low | Docs | docs/review/scanner-contract.md does not mention `X-Tenant-Id` or the `tenant` claim. The WebApp login now depends on it (see N-6). |
| N-12 | STILL OPEN | Low | Performance | `LoadDtosAsync` loads every user with roles and filters by company in memory (UserEndpoints.cs:70-91), and runs after every create and update (:142,190). |

## New findings

**N-13. `DELETE /api/handling-contracts/{id}` returns 204 and changes nothing.**
Severity: Medium. Category: Bug.
Evidence: The route is now mapped (SAPI/Endpoints/AirlineHandlingContractEndpoints.cs:46-49), but `Deactivate` (:205-224) finds the contract, checks the company and calls `SaveChangesAsync` with nothing changed (:221). `AirlineHandlingContract` has no deactivate method; `IsActive` has a private setter and is only set in `Create` (SDOM/Aggregates/HandlingContracts/AirlineHandlingContract.cs:14,42). The WebApp gets a success status (WEB/Services/HandlingContractApiClient.cs:63-70) and shows the contract as deactivated, but it stays active and still drives handling assignment. The REVIEW-REPORT lists this route as fixed. This is the same defect as N3 for companies.
Fix: add `Deactivate()` to `AirlineHandlingContract` (set `IsActive = false`), call it in the handler, and do the same for `Company` (N3). A behaviour test that calls DELETE and then GET would have caught both.

**N-14. Signing in again while signed in can mix two tenants in one WebApp session.**
Severity: Low. Category: Bug.
Evidence: `AuthApiClient` is registered with `AuthTokenHandler` (WEB/Program.cs:57-58), so the login request carries the current session's bearer token (AuthTokenHandler.cs:39-40) as well as the new `X-Tenant-Id` (AuthApiClient.cs:10). The Scanner middleware takes the tenant from the token claim first and reads the header only when there is no claim (SAPI/Tenancy/ScannerTenantMiddleware.cs:14-16). The login page does not redirect signed-in users (WEB/Components/Pages/Login.razor has no auth check). A user signed in for AYT who signs in for SAW is checked against the AYT database, and the cookie then stores tenant SAW (WEB/EndPoints/AuthEndpoints.cs:42) next to an AYT token. Calls keep reading AYT data while the UI says SAW, and the next refresh sends the AYT refresh token to SAW (AuthTokenHandler.cs:29,64) and fails. No data of another tenant is exposed, because the API uses the token.
Fix: send login through the bare `"refresh"` client (no `AuthTokenHandler`), and let the Scanner middleware refuse a header that names a different tenant from the token, as TAPI does (TenantHeaderMiddleware.cs:41-46).

**N-15. The anonymous TextMessageParser token endpoint runs PBKDF2 for every request.**
Severity: Low. Category: Security.
Evidence: `POST /api/textparser-auth/client-token` is anonymous (SHR/Aero.Shared.WebUtilities/EndPoints/AuthEndpoints.cs:62-64) and verifies the secret with PBKDF2-SHA256 at 100,000 iterations (SHR/Aero.Shared.Infrastructure/Services/PasswordHasherService.cs:10,29) whenever the client id exists (ClientAppManager.cs:15-24). The only limit is the gateway's general per-IP window of 300 a minute (gateway appsettings.json:24-29, Gateway/Program.cs:15-21). Client ids are predictable (`Aero.Fids`, SHR/Aero.Shared.Contracts/Tenancy/ClientAppIds.cs:9), so a few clients can keep the TAPI CPU busy and slow the message loop that runs in the same process [unconfirmed]. Guessing is not a risk if secrets are long random values.
Fix: give the token route its own tight rate-limit policy, or, since client secrets are machine-generated high-entropy values, store a SHA-256 hash and compare in constant time instead of PBKDF2.

**N-16. One Aero.Fids secret opens the TextMessageParser of every tenant.**
Severity: Low. Category: Security.
Evidence: The tenant migrations create `Aero.Fids` for every airport with the same configured secret (TEN/Program.cs:45-62; AppHost.cs:35), and FIDS reads that one secret (AppHost.cs:93). Because any client app of a tenant may get a TextMessageParser token (owner's decision), whoever holds the FIDS secret can post and acknowledge messages for every tenant, not only read flights. Each piece is by design; the combination is worth knowing before external systems are added.
Fix: none needed now. When the per-client restriction comes, do not let `Aero.Fids` call the TextMessageParser, or give each tenant its own FIDS secret.

**N-17. The token flow has stale examples and comments.**
Severity: Low. Category: Docs.
Evidence: TAPI/TextMessageParser.http:4 uses client id `Aero.Scanner`, but only `Aero.Fids` is created now (TEN/Program.cs:45-47 and the comment there); the "Fixed after the agents' snapshot" table in REVIEW-REPORT.md still says four client apps are seeded for every airport. TMPT/Infrastructure/ApiFactory.cs:66 says the token comes from `/api/auth/client-token`; the path is `/api/textparser-auth/client-token` (TAPI/Auth/ClientTokenHandler.cs:53). A token without a `tenant` claim gets "The X-Tenant-Id header is required." (TenantHeaderMiddleware.cs:40,59-62), which sends the caller in the wrong direction.
Fix: use `Aero.Fids` or a placeholder in the .http file, fix the comment, and answer a token without a tenant with 401 and a matching message.

**N-18. The WebApp build now needs Node.js and may run `npm ci` through npm.cmd.**
Severity: Low. Category: Maintainability.
Evidence: WEB/Aero.Scanner.WebApp.csproj:25-54 (uncommitted) runs `npm ci` when `node_modules\.package-lock.json` is missing and then Tailwind with `node` before every build, and `app.gen.css` is no longer in git (.gitignore). Any machine or container that builds the solution without Node fails unless it passes `-p:SkipTailwindBuild=true`. The csproj's own comment says npm's `.cmd` launcher breaks on the `&` in a path such as `Z&M`; the Tailwind step avoids it, but `npm ci` still goes through `npm.cmd`, so a clean checkout in this folder may fail [unconfirmed]. The csproj also changes `UserSecretsId` (:10), so existing user secrets for the WebApp no longer load.
Fix: document the Node requirement in README, check a clean build in a `&` path, and mention the UserSecretsId change to the team.

**N-19. WebApp sign-in errors are not logged.**
Severity: Low. Category: Best practice.
Evidence: WEB/EndPoints/AuthEndpoints.cs:34-37 catches every non-cancellation exception from the login call and redirects to `/login?error=server` without logging it. With the new airport field, a wrong gateway address, an unknown tenant answered with 500 (see 20, N-1) and a network failure all look the same to the user and leave no trace in the logs.
Fix: inject `ILogger` and log the exception with the tenant id before redirecting.

**N-20. A client token stays valid after its client app ends.**
Severity: Info. Category: Security.
Evidence: `ClientAppManager.VerifyAsync` checks the begin and end dates only when the token is issued (SHR/Aero.Shared.Infrastructure/Tenancy/ClientAppManager.cs:20-22). The token lives `Jwt:ExpiryMinutes` = 60 (TAPI/appsettings.json:17) and nothing revokes it, so a client app whose end date passes or whose secret is replaced keeps access for up to an hour.
Fix: acceptable as is; shorten the lifetime if client apps are ever revoked in a hurry.
