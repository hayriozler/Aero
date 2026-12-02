# Aero solution review: status on 2026-12-02

This is the re-run of the review dated 2026-11-30 (kept as [REVIEW-REPORT-2026-11-30.md](REVIEW-REPORT-2026-11-30.md)).
**No application code was changed for this re-run.** The code changes that happened in between are listed in section 2.

## How this was done

- A clean full build of every project (`dotnet build Aero.slnx --no-incremental`), with the analyzer messages captured as SARIF and converted to [diagnostics.csv](diagnostics.csv). The previous run is kept as [diagnostics-2026-11-30.csv](diagnostics-2026-11-30.csv).
- All five test projects were run.
- Five agents re-read the code, one per area, and marked each old finding FIXED, CHANGED, STILL OPEN or CANNOT TELL, with file and line in the new layout. They also looked for new problems in the code that changed. Nothing was run, so runtime claims are marked [unconfirmed].
- **✔** below means I checked it in the code myself on 2026-12-02. Everything else is an agent's finding that I have not re-checked.

| Status report | Area | Old findings | Fixed | Changed | Still open | New |
|---|---|---|---|---|---|---|
| [structure-status.md](structure-status.md) | Structure, build, CI, repo hygiene | 27 | 8 | 9 | 10 | 5 |
| [flight-status.md](flight-status.md) | Flight | all of flight.md | 4 | 3 | the rest (see report) | 4 |
| [fids-gateway-status.md](fids-gateway-status.md) | FIDS and Gateway | 30 | 3 | 7 | 20 | 6 |
| [scanner-tmp-status.md](scanner-tmp-status.md) | Scanner and TextMessageParser | 13 causes + 26 findings | 13 causes, 4 findings | 5 | 17 | 6 |
| [shared-security-status.md](shared-security-status.md) | Shared, Aspire, security | all of shared-security.md | 4 | 9 | 16 | 7 (+1 cannot tell) |

Counts overlap: several problems were found by more than one agent (for example the role-permission save).

---

## Updates after this report was first written (2026-12-02)

- **#4 `node_modules`:** untracked and ignored (see the table in section 3). `scheduled_tasks.lock` and `Program.cs.bak` were also deleted, and `*.bak` files are ignored.
- **#6 FIDS board load:** fixed (see the table in section 3). This also closes the `client-token` part of H3 in the Shared and security report, and H4/H5 (service name, reference, endpoint) in the FIDS report.
- **#1 role-permission save, #2 Scanner migrations, #3 company swap, #8 Gateway:** all fixed (see the table in section 3). The Gateway is now a router that holds no signing keys; this is a design change from the original edge-authentication idea.
- **FIDS:** `<persist-component-state />` added to `_Host.cshtml`, and the board data bugs are fixed with tests (mapper index shift, rules keyed by flight type, one filter with the tenant-local date, eviction with pushes to screens, a singleton bootstrapper that retries failures and does not overwrite live state). The AppHost passes no `Jwt__Key` to `flight-api` (#7) and the audit endpoint (#9) are still open.
- **#7 and #10:** fixed (see the table in section 3). The AppHost has a new `flight-jwt-key` parameter that you need to set once.
- **By design, not findings:** the shared audit endpoint being open to Scanner roles, and the anonymous TextMessageParser endpoints.
- **Files:** `README.md`, `CLAUDE.md` and `ci.yml` no longer say that the AppHost skips the Gateway or Scanner, or that Scanner does not build.
- **Key rotation (decision 4):** you said it is not important, so it is left as is. The old key stays in git history.
- The per-area status reports below were written before these changes; each now has a short update note at the top.

---

## 1. Build, tests and diagnostics

| | 2026-11-30 | 2026-12-02 |
|---|---|---|
| Projects that build | 27 of 35 | all (0 errors, 0 warnings) ✔ |
| Compiler and analyzer messages | 104 errors, 14 warnings, 90 notes | 0 errors, 0 warnings, 97 info |
| Test projects | 1, did not compile | 6, all pass (Architecture 6, Fids 39, Flight 1, Gateway 12, Scanner 2, TextMessageParser 234 passed + 3 skipped) ✔ |

The 97 remaining messages are all info level: `CA1861` (59, constant arrays), `CA1862` (17), `CA1822` (10, could be static; the Scanner ones may be methods that forgot to update state), `SYSLIB1045` (3), `xUnit1004` (3), `CA1869` (2), `CA1068`, `CA1859` and `CA1860` (1 each). None blocks anything.

The four new test projects total about 170 lines, so they check structure, not behaviour. `tests/Aero.Architecture.Tests` is the useful one: it enforces the layering rules.

---

## 2. What changed since 2026-11-30

All committed, except the Scanner work, which is uncommitted at the time of writing.

- **Layering:** Application no longer references Infrastructure in Shared, Fids and Flight; `Gateway` and `Flight.Web` no longer pull in the data layer. `Application` uses interfaces (`IDataStoreContext`, `IFidsDbContext`, `IFlightDbContext`); Infrastructure wires itself with `AddFidsInfrastructure()` and `AddFlightInfrastructure()`. Enforced by `Aero.Architecture.Tests`.
- **Naming:** Flight folders, projects and namespaces are all `Aero.Flight.*`. The base entity `Flight` is now `OpsFlight` (no schema change; EF reports no pending model changes).
- **Logging:** `LoggerService<T>` was removed in favour of `ILogger<T>`.
- **Repo structure:** everything moved under `src/` and `tests/`; `Aero.Host` is now `Aero.AppHost`; `Aero.Scanner.Shared` is now `Aero.Scanner.Contracts`. New: `global.json`, dotnet-ef tool manifest, `.gitattributes`, README, root `CLAUDE.md`, CI workflow.
- **Scanner:** moved onto the Shared identity model (user, role, permission, token, audit) with a Scanner-owned `ScannerUserProfile` for the company link. A small `ILoginClaimsProvider` hook in Shared puts the company claims in the token and login response; Flight and Fids behave as before. The WebApp was updated to match, the Blazor analyzer errors were fixed in code, and sign-in was hardened (antiforgery, safe return URL, POST-only sign-out).
- **Removed:** the `Aero.Host` template and the legacy `Aero.Migrations` project; each service owns its migrations.

---

## 3. Fix these first

| # | Problem | Where | Status |
|---|---|---|---|
| 1 | **Saving a role's permissions deleted them all and added none** (the insert loop was commented out), so anyone with `role.manage` could strip every non-Admin role. Now it validates the codes against the Permission table, changes only the difference, and returns a result (updated, role not found, protected, unknown permissions) that the Flight, Scanner and Fids endpoints map to 204, 404, 409 and 400. Seven tests, and checked through the Scanner API on a real PostgreSQL. | `Shared.Application/Handlers/RolePermissions/SetRolePermissionsCommandHandler.cs`, `Shared.WebUtilities/RolePermissionResultExtensions.cs` | ✔ FIXED (was #2) |
| 2 | **Scanner could not start on a fresh database.** Now there is `Aero.Scanner.Migrations` (built like the TextMessageParser one) with an `InitialCreate` for the 46 Scanner tables, and the startup `MigrateAsync` is gone. The AppHost runs `scanner-migrations`, then `scanner-api`. Applied on a real PostgreSQL 17: it applies, a second run reports up to date, Scanner.Api seeds and starts, and login returns the company claims. | `src/Scanner/Aero.Scanner.Migrations`, `Aero.AppHost/AppHost.cs` | ✔ FIXED (new in the 2026-12-02 review) |
| 3 | **Company name and code were swapped on create and update.** Fixed with named arguments. Also fixed on the same endpoints: a lower-case duplicate code slipped past the duplicate check, an unknown company type threw, and a changed code on update would have failed on save (it is now rejected with 400). Checked through the API on a real PostgreSQL; no unit test (the endpoint methods are private). | `Scanner.Api/Endpoints/CompanyEndpoints.cs` | ✔ FIXED (new in the 2026-12-02 review) |
| 4 | **`node_modules` was tracked** (1,372 files). Untracked with `git rm --cached` and `node_modules/` added to `.gitignore`; the files stay on disk and `npm ci` restores them. | `src/Scanner/Aero.Scanner.WebApp/node_modules`, `.gitignore` | ✔ FIXED 2026-12-02 (uncommitted) |
| 5 | **The old JWT signing key is in git history.** The key is gone from `Flight.Api/appsettings.json`, but it must be rotated. A Scanner dev key and seed password are committed too (Development only), and `ExitPassword` "1234" is in `Scanner.Mobile/appsettings.json`. | git history; `src/Scanner/Aero.Scanner.Mobile/appsettings.json:4` | CHANGED (was #3) |
| 6 | **FIDS could not load flights.** Four things were wrong, all fixed 2026-12-02: `Fids.Web` called `https+http://api` (now `https+http://flight-api`); `fids-service` had no `WithReference(flightApi)` or `WaitFor(flightApi)` (added); no `client-token` endpoint was mapped (now `MapClientTokenEndpoint()` in `Flight.Api`, under `/{tenantId}/api/auth/client-token`); and `ClientTokenCommandHandler` built a token from empty `JwtOptions` and could never succeed (now uses the configured key, issuer and audience, the tenant, and the `FidsService` role that the Flight migrations seed with `flight.view`). Three new tests in `Aero.Fids.Tests` run the real handler and token service. Not run end to end against RabbitMQ and PostgreSQL [unconfirmed]. | `Fids.Web/Program.cs:117`, `Aero.AppHost/AppHost.cs`, `Flight.Api/Program.cs`, `Shared.Application/Handlers/Logins/ClientTokenCommandHandler.cs`, `ClientAppRoles.cs` | ✔ FIXED (uncommitted) |
| 7 | **`flight-api` got no `Jwt__Key` from the AppHost.** Now there is a `flight-jwt-key` parameter, passed to `flight-api` as `Jwt__Key`, like `fids-jwt-key` for Fids. You set it once in the AppHost user secrets (`Parameters:flight-jwt-key`, at least 32 bytes) and nobody needs a per-project secret. The README lists it. Not started through the AppHost yet. | `Aero.AppHost/AppHost.cs` | ✔ FIXED (uncommitted at the time of writing; you need to set the parameter once) |
| 8 | **The Gateway could not have worked** (undefined policies, schemes registered only when the keys were empty, empty keys, issuers that did not match, routes no backend serves, fixed localhost ports). It is now a plain router: no JWT setup or keys, because each backend validates its own tokens. Routes: `/api/**` to `scanner-api` (text message paths to `textmessageparser-api` first), `/flight/**` and `/fids/**` to those services with the prefix removed; destinations are Aspire service names; the rate limiter is per client address and applied to every route; the query string is no longer logged. It is in the AppHost together with `scanner-webapp`. `Aero.Gateway.Tests` (12) start the real gateway against fake backends. Not run through the AppHost. | `src/Gateway/Aero.Gateway`, `Aero.AppHost/AppHost.cs`, `tests/Aero.Gateway.Tests` | ✔ FIXED (redesigned) |
| 9 | **The shared audit endpoint is open to any Scanner role,** from any company, for any table and primary key. | `Shared.WebUtilities` audit endpoint, mapped by `Scanner.Api` | BY DESIGN (you confirmed 2026-12-02); not a finding |
| 10 | **Flights created without a flight type failed the foreign key.** A flight now defaults to `J` (scheduled passenger) in the domain (`FlightTypeCodes.ScheduledPassenger`), a blank type keeps the current one, and the create requests and their validators no longer require `flightTypeCode`. This covers the seasonal job, the creator job, inbound creates and the API. 13 tests in `Aero.Flight.Tests`; no schema change (EF reports no pending changes). Not run against a database. Still open from the same finding: the seasonal job stops at its first failing candidate, and an unknown type code still fails the foreign key (500). | `Flight.Domain/Ops/OpsFlight.cs`, `Flight.Domain/Metadatas/FlightTypeCodes.cs`, `Flight.Contracts/Requests/Flights/*CreateRequest.cs`, create validators | ✔ FIXED (new in this round) |
| 11 | **Cross-company access:** bags, containers and handheld terminals have no ownership check (HHT assign is now operator-only). | `Scanner.Api` endpoints | STILL OPEN |
| 12 | **TextMessageParser:** every endpoint is anonymous. | `TextMessageParser.Api` | BY DESIGN (you confirmed 2026-12-02). The `.U` crash, `.W` field 4 validation and BSM-without-`.F` parser defects are still open and unchanged. |

---

## 4. Fixed since the last report

- **Any signed-in user could make themselves Admin** (old #1): user and role endpoints in Flight and Fids now require permission policies.
- **Web apps called a service name that does not exist** (old #4, Flight part): `Flight.Web` now uses `flight-api`.
- **No one could sign in to FIDS** (old #5): `/login` and `/logout` handlers, cookie sign-in and bearer auth exist (see "still open" for the remaining token-state problem).
- **The FIDS tenant database was never created** (old #6): `Aero.Fids.Migrations` now creates, migrates and seeds it and writes the connection string.
- **Untracked Aspire template `Aero.Host/` and the legacy migrations project** (old #8): gone.
- **Scanner did not compile** (all 13 root causes) ✔.
- **Layering, naming, missing `global.json`, tool manifest, CI, README, `.gitattributes`** (structure items H3, H4, M4, M9, M10, L1, L4, L5).
- **Refresh-token race** (shared M1): fixed with a conditional update. Reuse detection, the token-hash index and a purge job are still missing.
- **Token lifetime:** `ExpiryMinutes` is honoured and JWT options are validated at startup. Tokens now last 8 hours, but there is still no refresh in `Flight.Web`.

---

## 5. Still open, by area

Full detail, with file and line for each, is in the status reports.

**Security and identity** ([shared-security-status.md](shared-security-status.md))
- No login rate limiting or lockout; refresh tokens are not revoked on password change, reset or deactivation; no validators for login, refresh and change-password (the validation filter silently passes when no validator exists).
- `ExtraClaims` has no deny-list for reserved claim types (`sub`, `role`, `tenant`); no provider is registered that abuses it today.
- The anonymous `X-Tenant-Id` header on `/api/fids-auth` lets callers probe which tenants exist.
- The 8-hour FIDS cookie is not tied to the user staying active; the FIDS cookie scheme forwards to JWT whenever any bearer header is present.
- Scanner has its own bearer setup that can drift from the shared one.
- The shared audit endpoint being open to any Scanner role is by design (you confirmed it), so it is not listed as a problem.

**FIDS and Gateway** ([fids-gateway-status.md](fids-gateway-status.md))
- Logout has no antiforgery check; an unknown tenant on the token API returns 500; the eager bootstrapper can stop the host if the tenant store throws, and queue messages can be lost (M3).
- The list-screen removal push sends a whole-board snapshot and was not tried in a browser; the board window is now today and tomorrow in the tenant time zone.
- Nothing in the FIDS or Gateway changes was run through the AppHost with RabbitMQ and PostgreSQL [unconfirmed].

**Flight** ([flight-status.md](flight-status.md))
- Resource-count rules add duplicate resources on every update; a deleted flight publishes "updated"; created events carry a wrong flight id; unknown message types block the inbox; the HTTP resilience handler still retries POST, PUT and DELETE.
- `src/Flight/CLAUDE.md` and `MigrationCommands.ps1` still describe the old layout.

**Scanner and TextMessageParser** ([scanner-tmp-status.md](scanner-tmp-status.md))
- The BSM, BCM, BUM, CHG and DEL message handlers only log or throw `NotImplementedException`.
- Company deactivate does nothing; user creation is two saves with no transaction, so a failure leaves a user without a profile and denied everywhere; company claims are a snapshot taken at login or refresh.
- The WebApp does not refresh tokens, and the bag client calls routes that do not exist and swallows errors.

**Structure and hygiene** ([structure-status.md](structure-status.md))
- Tracked files that should not be: none left. `node_modules`, `scheduled_tasks.lock` and `Program.cs.bak` are removed and `.gitignore` covers `node_modules/`, `*.bak` and `scheduled_tasks.lock`.
- Dead `FrameworkMetadata` and `ProjectMetadata` items and a wrong `InternalsVisibleTo` remain in the Flight csproj files.
- `Directory.Build.props` settings are still repeated per project; style analysis is not enforced.
- Application still uses EF Core directly (`using Microsoft.EntityFrameworkCore` in many files, and `Shared.Application` references Npgsql); the architecture rule only forbids project references.
- The Gateway Dockerfile still uses 10.0 base images.
- CI lists projects one by one, so a new project is silently skipped.
- Everything is started by the AppHost now. The `flight-jwt-key` parameter must be set once in its user secrets.

---

## 6. Suggested order

1. **Quick, mechanical:** done (`node_modules`, `scheduled_tasks.lock`, `Program.cs.bak`, the swapped `Company.Create` arguments).
2. **Role-permission insert loop:** done (#1).
3. **Make Scanner runnable:** done (#2, #7, #8).
4. **FIDS end to end:** the board load is fixed (#6); still open are `<persist-component-state />` in `_Host.cshtml`, the mapper and board data bugs, and a run against RabbitMQ and PostgreSQL to confirm it.
5. **Security:** rotate the old key (#5), lock down the shared audit endpoint (#9), login rate limiting and session revocation, a deny-list for extra claims.
6. **Gateway:** done (#8); it is untested through the AppHost.
7. **Flight and TextMessageParser correctness** (#10, #12), then the cross-company checks in Scanner (#11).
8. **Tests:** the four new test projects only check structure; cover login, permissions, flight create and update, and the parsers.

## 7. Decisions I need from you

1. **Gateway:** answered by use: the Scanner WebApp calls `api-gateway`, so it stays, as a router only. Say so if you want edge authentication back; that would need one key setting per service and matching issuers.
2. **Scanner migrations:** a new `Aero.Scanner.Migrations` project next to the service (matching Flight and Fids), or fold Scanner's tables into an existing migrations project?
3. **Shared audit endpoint:** restrict it by permission, or by an allow-list of entity types per host?
4. **Key rotation:** the old Flight signing key is in git history. Rotate it now, and do you want the history rewritten or only the key replaced?
