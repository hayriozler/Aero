# Review: Scanner and TextMessageParser

Method: static reading only. Nothing was built, run or tested. Compile and runtime claims come from reading signatures and references; items marked **[unconfirmed]** depend on framework behaviour I did not execute.

Path shorthands: `TMP/` = TextMessageParser/Aero.TextMessageParser.Api, `SAPI/` = Scanner/Aero.Scanner.Api, `WEB/` = Scanner/Aero.Scanner.WebApp, `MOB/` = Scanner/Aero.Scanner.Mobile.

## Part 1. Why Scanner does not compile (root causes)

The common cause: identity (users, roles, permissions, tokens, auth DTOs) moved out of Scanner into `Shared` (commits 9ecb68d, 0dc8137), and the Scanner consumers were not migrated. This is not a set of missing `using` lines only: the Shared model has a different shape.

| # | Cause | Evidence | Fix direction |
|---|---|---|---|
| C1 | Deleted namespaces still imported: `Domain.Aggregates.Roles`, `Domain.Aggregates.Permissions`; `Role`, `Permission`, `RefreshToken`, `UserRole`, `RolePermission` now live in `Aero.Shared.Domain.Identity` | SAPI/Services/DataSeedService.cs, SAPI/Extensions/References/{Role,Permission,User,RefreshToken,UserRole,RolePermission}Configuration.cs; SAPI/Persistence/AeroScanDataContext.cs:48-49 (no using) | Decide first (see C2), then fix imports |
| C2 | Shared model differs from what Scanner expects. `Role` has `Id`/`Description` (no `Name`, `DisplayName`, `RolePermissions`, `AddPermission`, `SetPermissions`); `Permission` has `Code`/`Description` (no `Id`, `Name`, `Group`; `Create` takes 2 args); `RolePermission` is keyed by `PermissionCode` with no navigations; `User` has no `DisplayName`, `UserRoles`, `UpdateDetails`; `ScannerUser.Create` has no `displayName` parameter | Shared/Aero.Shared.Domain/Identity/*; UserEndpoints.cs:123,161; DataSeedService.cs:85-110; RoleEndpoints.cs; PermissionEndpoints.cs; Role/Permission/User configurations | Adopt the Shared model and rewrite Scanner role/permission/user endpoints (or reuse the Shared handlers), or keep Scanner's own model. This is a design decision |
| C3 | `PasswordHasherService.Hash` is an instance method, called statically | UserEndpoints.cs:122,203; DataSeedService.cs:88,98,107 | Inject `IPasswordHasherService` |
| C4 | Audit log types deleted but still referenced: `UserLog`, `RoleLog`, `PermissionLog`, `SystemConfigurationLog` | AeroScanDataContext.cs:71-75; the four configurations; Persistence/Configurations/Audit/SystemConfigurationLogConfiguration.cs | Use `Shared.Domain.Identity.Audits` types or restore |
| C5 | `BaseAuditConfiguration<T>` moved to `Aero.Shared.Infrastructure.Persistence.Configuration`; not imported (no global usings) | SAPI/Persistence/Configurations/Audit/*.cs | Add using |
| C6 | Auth DTOs moved to `Aero.Shared.Contracts.*` (`LoginRequest`, `ChangePasswordRequest`, `RefreshRequest`, `UserDto`, `RoleDto`, `PermissionDto`, `AuditEntryDto`, role/permission requests); Scanner.Api still imports `Aero.Scanner.Shared.*` | SAPI/Validators/AuthValidators.cs:6, Endpoints/{User,Role,Permission,Audit}Endpoints.cs | Update usings |
| C7 | `IDataContext` no longer exists (now `IDataStoreContext`) | SAPI/Program.cs:28 | Rename; also register `ITenantContext` and `AddSharedAuth` |
| C8 | `MapAuthEndpoints` now in `Aero.Shared.WebUtilities.EndPoints`, not imported. Adding the import makes `MapAuditEndpoints` ambiguous with Scanner's own `AuditEndpoints` | SAPI/Program.cs:87-88 | Import and pick one audit endpoint |
| C9 | Missing package references: `Microsoft.AspNetCore.Authentication.JwtBearer` and `Bogus` | SAPI/Aero.Scanner.Api.csproj; Extensions/InstallServices.cs:6; Services/DataSeedFakerService.cs:5 | Add PackageReference |
| C10 | `DbSet` members hide base `DataStoreContext` sets (`RoleSet`, `PermissionSet`, `UserSet`) with other types; warnings are errors (Directory.Build.props:8) | AeroScanDataContext.cs:48-50 | Remove the duplicates |
| C11 | WebApp has no reference to `Aero.Shared.Contracts` (and none arrives transitively) | WEB/Aero.Scanner.WebApp.csproj; Components/_Imports.razor:17-19 | Add ProjectReference |
| C12 | WebApp reads `DisplayName`, `CompanyCode`, `CompanyName`, `CompanyType` from `LoginResponseDto`, which has none of them | WEB/EndPoints/AuthEndpoints.cs:72-75; Services/AuthTokenHandler.cs:94-97 | Define the Scanner login contract |
| C13 | Two `CreateUserRequest`/`UpdateUserRequest` types. Users.razor resolves to Shared.Contracts (no `CompanyCode`) but passes 5 arguments; `UserApiClient` takes the Scanner.Shared type | WEB/Components/Pages/Users.razor:328,333 | Delete one of the duplicates |

## Part 2. Findings

### Critical

**1. Scanner: `ScannerUser.Create` always throws** (Scanner/Aero.Scanner.Domain/Aggregates/Users/ScannerUser.cs:14)
`(ScannerUser)User.Create(...)` casts an object whose runtime type is `User`. Every user creation and the startup seeding throw `InvalidCastException` once the project compiles.
Fix: construct `new ScannerUser { ... }` through a protected `User` constructor.

**2. Scanner: the EF model and schema cannot work after the compile fixes**
- `DataStoreContext` maps `DbSet<User>`, so `ScannerUser` is a derived type; `HasKey`/`ToTable` on it (UserConfiguration.cs:8-13) is rejected by EF **[unconfirmed at runtime]**.
- `UserRole` is mapped to the `Roles` table, the same table as `Role` (Extensions/References/UserRoleConfiguration.cs:11).
- No Scanner migrations exist in the solution (Migrations/ has Airport/Fids/Tenant/TextMessageParser folders only), yet startup calls `MigrateAsync` and then seeds.
Fix: settle the identity model, map `UserRole` to `UserRoles`, add a Scanner migrations project.

**3. Scanner: login and authorization are broken end to end**
- The Shared token (Shared/Aero.Shared.Infrastructure/Services/JwtTokenService.cs:19-31) carries no `company_type`/`company_code`; every policy in InstallServices.cs:35-58 except `AnyRole` requires `company_type`, so all of them deny.
- Scanner.Api validates with `Jwt:SigningKey`/issuer `aeroscan`; the Shared issuer signs with `JwtOptions.Key`.
- The API returns `ApiResponse<LoginResponse>`; the WebApp deserializes the body directly as `LoginResponseDto` (WEB/Services/AuthApiClient.cs:14, AuthTokenHandler.cs:71), so fields are null and `foreach (response.Roles)` throws.
Fix: one token/contract definition with the company claims, unwrap `Data`, add an integration test for login then a protected call.

### High

**4. TextMessageParser: a valid `.U` element crashes the parser** (TMP/Parsers/Elements/ElementU.cs:26,31)
`parsedText[4].Span[0]` and `parsedText[7].Span[2]` run on empty fields, which the validator allows. `.U///T//MIA//AA614` (an IATA example already listed in SpecAlignmentTests.cs:35, which only tests the validator) in a BUM throws `IndexOutOfRangeException`; the message ends as ERROR and the bag removal is lost, although `.U` is optional.
Fix: `FirstCharOrDefault`, and split the flight only when the field is non-empty. Add parse (not only validate) tests for all spec examples.

**5. TextMessageParser: unvalidated `.W` field fails the database insert** (TMP/Parsers/Elements/Validators/BaggageWeightElementValidator.cs:56; BaggageWeightElement.cs:191; ParsedMessageConfiguration.cs:28)
If field 4 is not `CM`/`IN` it is stored as `UncheckedWeight` with no check. `.W/K/001/20/ABCDEFGHIJK` passes validation, then fails `varchar(10)`. FailureClassifier.cs:14 treats any `DbUpdateException` as transient, so it is retried 3 times and the whole BSM is lost.
Fix: validate field 4 (numeric, max length); classify by `PostgresException` (`IsTransient`/SqlState), not by `DbUpdateException`.

**6. TextMessageParser: messages are processed and published out of order** (TMP/Services/MessageProcessingService.cs:18-25, 78-81)
`RETURNING` has no order and the batch runs with parallelism 4. A BSM and a following BSM DEL/CHG for the same bag can finish in reverse, so the DEL gets the lower `ParsedMessage.Id`. A consumer reading by id applies the delete first and the bag stays active. The `afterId` cursor (ParsedMessageEndpoints.cs:29) can also skip an id that commits late.
Fix: keep order per flight/bag (partitioned or sequential processing); expose `TextMessageId`/received time for consumers; do not rely on `afterId` without re-reading unconsumed rows.

**7. TextMessageParser: all endpoints are anonymous** (TextMessageEndpoints.cs:60; ParsedMessageEndpoints.cs:39,67; Program.cs has no auth)
Anyone who reaches the service can inject BSM DEL/BUM messages, read passenger names, seats and security numbers, and mark ids consumed so the real consumer never sees them (ids are sequential).
Fix: authentication plus separate policies for ingest, read and acknowledge. Do not rely only on the gateway.

**8. TextMessageParser: the test project does not compile** (Aero.TextMessageParser.Api.Tests.csproj, uncommitted change)
The `Microsoft.EntityFrameworkCore.InMemory` PackageReference was removed, but Infrastructure/ApiFactory.cs:25 and TestDbContextFactory.cs:10 still call `UseInMemoryDatabase`. The restored project.assets.json has no such library.
Fix: restore the reference, or better move to Testcontainers PostgreSQL (see 25). Directory.Packages.props:68 also pins InMemory 10.0.14 against EF 11.

**9. Scanner: "Deactivate user" does nothing** (SAPI/Endpoints/UserEndpoints.cs:177-191)
It never calls `user.Deactivate()`, saves no change and returns 204. A dismissed operator keeps access.
Fix: deactivate, revoke refresh tokens, test it.

**10. Scanner: seeding and fake data run on every start, with fixed passwords** (SAPI/Program.cs:68-75; Services/DataSeedService.cs:88,98,107)
In production this creates admin/supervisor accounts with passwords in source control and inserts dummy flights into operational data.
Fix: development-only; take initial passwords from secrets and force a change; run migrations as a separate job.

**11. Scanner: cross-company data access (IDOR)**
- DepartureBagEndpoints.cs:13-20: any authenticated user reads bags and passenger data of any flight.
- ContainerEndpoints.cs:18,32: reads need only authentication; supervisors can create containers on other companies' flights.
- HandheldTerminalEndpoints.cs:131-158: assign/unassign has no ownership check, so a supervisor can take another company's terminal.
- AuditEndpoints.cs:24: any role, including baggage agent, reads audit snapshots of any entity.
- DashboardEndpoints.cs:22: ramp supervisors see all companies.
Fix: apply the company filter used by the flight endpoints centrally (query filter or resource authorization).

**12. Scanner: message handler registrations are invalid** (SAPI/Extensions/InstallServices.cs:68-78; Services/BaggageMessagesHandlers)
Singletons depend on the scoped `AeroScanDataContext` (fails scope validation in Development). `IBaggageMessageHandler<TextMessageBumRequest>` is registered twice (CHG and BUM), so CHG is unreachable. CHG/DEL/BUM/BCM throw `NotImplementedException`; BSM only logs and returns success, so a caller would believe bags were stored.
Fix: scoped, keyed by message type; fail explicitly until implemented. `BaggageEndPoint` is not mapped.

**13. WebApp: token refresh will lose the session** **[unconfirmed at runtime]** (WEB/Services/AuthTokenHandler.cs:22-37, 87-118)
In Blazor Server interactive circuits `HttpContext` is not a safe source and the cookie cannot be rewritten after the response started (the failure is swallowed). The API revokes the old refresh token on use (RefreshTokenCommandHandler), so a later refresh, or two parallel API calls, presents a revoked token and calls turn into 401 after the 15 minute access token.
Fix: a server-side token store per user/session with a single-flight refresh lock.

**14. TextMessageParser: BSM without `.F` is accepted with a blank flight** (TMP/Parsers/Messages/Bsms/BsmParserBase.cs:16; BsmFields.cs:30-76)
`.F` is conditional and `.I` is parsed but never mapped. An inbound/terminating BSM (`.V .I .N`) becomes a `ParsedMessage` with empty airline, flight and date and no inbound data, reported as processed.
Fix: require `.F` or `.I`; map the inbound flight; reject or flag otherwise.

### Medium

**15. Absent `.S` is published as "not authorised"** (TMP/Services/ParsedMessageFactory.cs:31; BsmFields.cs:23-25). Without `.S`, `AuthorityToLoad/Transport` and `BagTagStatus` are stored `false`, not null. A consumer may block or offload bags. Use `bool?`.

**16. Passenger data is dropped** (BsmFields.cs:50-51). Repeated `.P` lines keep only the last; additional given names (`.P/2SMITH/JOHN/JANE`) are discarded; without a given name the name starts with a space.

**17. Unbounded bag tag expansion** (BsmFields.cs:79-88). One 4000 character message can hold about 200 `.N` lines of 999 tags, about 200k rows from one anonymous request, and `GET /api/parsedmessages` then returns them all. Cap tags per message and de-duplicate.

**18. Trailing whitespace rejects whole messages** (TMP/Extensions/ParserExtensions.cs:31-97). `ENDBSM ` gives 400; `CHG ` or a padded element line gives UNKNOWN_ELEMENT. IntakeTests.cs asserts this, so confirm it is intended; if the feed pads lines, trim at the end of each line.

**19. No claim ownership** (MessageProcessingService.cs:29-57, 86-105). No concurrency token: if recovery re-queues a still running message (`StaleThreshold` 2 min), both workers complete it and duplicate error rows; the unique index only protects parsed rows. Add `xmin` or compare `AttemptCount`. Retries have no backoff, and stale-exhausted rows get no error row.

**20. 500 responses expose exception text** (Shared/Aero.Shared.WebUtilities/Middlewares/ExceptionHandlingMiddleware.cs:49, used by both APIs). Database details reach callers. Also a message containing NUL would reach the insert and return 500 **[unconfirmed]**; reject control characters with 400.

**21. Scanner endpoint bugs**
- `GET /api/departure/bags/{tag}` has no `Include`, and `ToDto` dereferences `FlightPassenger.Flight`: every found bag gives a NullReferenceException (DepartureBagEndpoints.cs:59-68, 214-226). Project to the DTO.
- The same lookup ignores `IsDeleted` and flight date, and the only index is `(FlightPassengerId, TagNumber)`, so it scans; tag numbers recur.
- RoleEndpoints.cs:122 runs a synchronous query per permission id inside a LINQ filter; lines 94 and 130/169 of Role/User endpoints loop one query per item. Use one `Contains` query.
- User create (UserEndpoints.cs:123-137) and contract create (AirlineHandlingContractEndpoints.cs:142-147) save twice without a transaction; contract overlap is checked only on create and is racy (use an exclusion constraint).

**22. WebApp calls routes that do not exist and hides errors** (WEB/Services/DepartureBagApiClient.cs:12, ArrivalBagApiClient.cs:12). `/api/bags?flightKey=` versus `/api/departure/bags?flightId=`: the bag list is always empty because `catch` returns `[]`. The same pattern in other clients (DepartureFlightApiClient.cs:18, DashboardApiClient.cs:13) makes outages and 401s look like "no data" on an operations screen. Return a result/error and show it. Related, **[unconfirmed, outside scope]**: Gateway/appsettings.json routes only `/api/scanner/**` for Scanner, names policies `ScannerPolicy`/`SharedPolicy` that Gateway/Program.cs does not define, and the AppHost has no Scanner or gateway resource named `api-gateway`.

**23. WebApp sign-in hardening** (WEB/EndPoints/AuthEndpoints.cs:42-47, 49). `DisableAntiforgery` allows login CSRF; `IsWellFormedUriString(..., Relative)` probably accepts `//other-host` (open redirect, **[unconfirmed]**); sign-out is a GET. Use `Results.LocalRedirect`, keep antiforgery, POST for sign-out. No rate limit or lockout on login either.

**24. Mobile** (MOB/)
- appsettings.json:4 holds the exit password in plain text, embedded in the APK (csproj:36) and compared directly (ViewModels/MainMenuPageViewModel.cs:65).
- `HhtName` and `GatewayUrl` are empty and embedded, so the committed build always shows the configuration error screen and each device needs its own build. Use per-device provisioning with SecureStorage/Preferences.
- AndroidManifest.xml:3 `allowBackup="true"`.
- Immersive mode is not kiosk lock: Home/recents still leave the app. Use lock task mode if that is the goal.
- Menu titles are built once (MainMenuViewModel.cs:35-39), so a language change does not retranslate them.
- Functionally a shell: pages are stubs, with no API client, authentication, offline queue or barcode input. `MainPage` and `ExitPasswordViewModel` are leftovers.

**25. Test coverage**
- TextMessageParser: claim SQL, retry, recovery and the parsed-message endpoints have no behavioural test (skipped for lack of PostgreSQL, ProcessingTests.cs:357, StartupTests.cs:610). "SourceGuard" tests assert source text and pass while behaviour is wrong. `TestParserDbContext` tests a different model setup than production. Add Testcontainers PostgreSQL tests that apply the real migrations.
- TestResults/after.trx is ignored by .gitignore (fine).
- Scanner (API, domain, WebApp, mobile): no tests at all.

**26. Audit is not atomic** (Shared/Aero.Shared.Infrastructure/Interceptors/AuditInterceptor.cs, `SavedChangesAsync`). Audit rows are saved in a second `SaveChanges` after the business commit; a failure there returns an error for a committed change and loses the audit. Wrap in one transaction (inside the execution strategy).

### Low

- Dead code that would be wrong if enabled: ReportEndpoints.cs queries non-existent `baggage.*`/`flight.*` tables and is unmapped; `BagTagNumber` / `BagTagNumberService` require a Luhn check digit and a 3 char airline prefix, while the parser produces 4 digit prefix plus 6 digit serial; ScanEndpoints/ReconciliationEndpoints are fully commented out.
- Sensitive data logging is on for DEBUG builds in both APIs (passenger data, password hashes in logs).
- `MigrationsHistoryTable("Migratons", ...)` typo (SAPI/Program.cs:33): fix before the first migration.
- TMP maps no health endpoints (`MapDefaultEndpoints` missing in Program.cs).
- The 4000 character limit is applied after the full body is read; set a request size limit.
- No retention for TextMessages, errors or consumed parsed rows, all containing personal data.
- A non-shutdown `OperationCanceledException` escapes the loop filter (MessageProcessingService.cs:181) and would stop the host; filter on `stoppingToken.IsCancellationRequested`.
- Company create checks the raw code while `Company.Create` upper-cases it (CompanyEndpoints.cs:82): a lower case duplicate gives 500.
- Dashboard.razor:295 relies on the client swallowing errors and there is no periodic error state.

## Suggested order
1. Decide the Scanner identity model (C2), then fix C1 to C13 and findings 1 to 3.
2. Findings 4, 5, 8 (small, contained fixes).
3. Findings 6, 7, 9, 10, 11.
