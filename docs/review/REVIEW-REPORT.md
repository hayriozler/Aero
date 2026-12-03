# Aero solution review: status on 2026-12-03

This is the third run of the review (the first was on 2026-11-30, the second on 2026-12-02). Earlier reports and diagnostics are in git history.

## How this was done

- A clean full build of every project with the analyzer messages written to SARIF and converted to [diagnostics.csv](diagnostics.csv).
- All six test projects were run.
- Five agents re-read the code at HEAD `c68ec97`, one per area. They marked each old finding FIXED, CHANGED, STILL OPEN or CANNOT TELL, and looked for new problems in the code changed since the last review (`0535272..c68ec97`: the TextMessageParser split, the tenant catalog, the migrations reset, tenancy in TextMessageParser, tenant log scopes, the FIDS tenant lookups). Nothing was run against a database, so runtime claims are marked [unconfirmed].
- Each finding has a **severity** (Critical, High, Medium, Low, Info) and a **category** (Bug, Security, Best practice, Maintainability, Performance, Hygiene, Docs).
- **✔** means I checked it in the code myself on 2026-12-03.

| Status report | Area | Old findings | Fixed | Changed | Still open | Cannot tell | New |
|---|---|---|---|---|---|---|---|
| [structure-status.md](structure-status.md) | Structure, build, CI, docs | 32 | 17 | 4 | 11 | 0 | 11 |
| [flight-status.md](flight-status.md) | Flight | 44 | 13 | 4 | 27 | 0 | 9 |
| [fids-gateway-status.md](fids-gateway-status.md) | FIDS and Gateway | 36 | 13 | 9 | 13 | 1 | 10 |
| [scanner-tmp-status.md](scanner-tmp-status.md) | Scanner and TextMessageParser | 45 (+13 compile causes) | 22 | 5 | 18 | 0 | 12 |
| [shared-security-status.md](shared-security-status.md) | Shared, Aspire, tenancy, security | 37 | 10 | 7 | 19 | 1 | 9 |

Counts overlap: some problems were found by more than one agent (for example the `ayt`/`AYT` seeding bug).

---

## Fixed after the agents' snapshot (2026-12-03)

These were reported against `c68ec97` and fixed the same day. The status reports were written before the fixes; structure M3 and M7 are marked there, the others still read as open.

| Problem | Reported as | Fix |
|---|---|---|
| **FIDS admin pages threw "No FIDS connection string is set for the current tenant".** `MainLayout` set the circuit's tenant after two awaits, so a page could inject the FIDS DbContext before the tenant was known. | FIDS H2 (circuit tenant race) | `Fids.Web/FidsTenantCircuitHandler.cs` sets the tenant in `OnCircuitOpenedAsync`, which Blazor calls before it creates any component, and again if the authentication state changes. It also refuses inactive tenants. The code in `MainLayout` is removed. ✔ builds; not run in a browser. |
| **The FIDS client app was never seeded,** so FIDS could not get a token from the Flight API and its boards started empty. Tenants are now created as `AYT`, but the Flight migrations checked `tenant.Id == "ayt"`, and only AYT ever got one. | Flight N-3, structure N-2 | Client apps are now created by the tenant migrations (`Aero.Tenant.Migrations/Seeder/ClientAppSeeder.cs`): `Aero.Flight`, `Aero.Scanner`, `Aero.Fids` and `Aero.TextMessageParser` for every airport (AYT and SAW), each with a random secret kept on later runs. The ids are in `Aero.Shared.Contracts/Tenancy/ClientAppIds.cs`. Only `Aero.Fids` has a role (`FidsService`); the others get a token without permissions until a role is added. ✔ builds, tests pass; not run against a database. |
| **Scanner.Api sometimes failed in Development with a duplicate key on `IX_ArrivalFlights_RemoteSystemId`.** The dummy-flight seeding ran on every start, and its ids (`ARR0003KL`) repeat between runs. | Not reported (found in use) | `DataSeedFakerService` seeds only an empty database. ✔ builds, Scanner tests pass. |
| **Scanner.Contracts referenced Scanner.Domain,** so the WebApp saw Domain types through it. | Structure M3 | Contracts has its own copies of the eight enums it exposes (`Aero.Scanner.Contracts/Enums`) and references only `Aero.Shared.Contracts`. Scanner.Api converts with `Mapping/EnumMappings.cs`; `EnumMappingsTests` fails if a pair drifts apart. Scanner.Api references Domain directly. Flight.Application uses `Microsoft.EntityFrameworkCore.Relational` instead of getting Npgsql through Shared.Application. ✔ builds, tests pass. |
| **Code style was not enforced in the build.** | Structure M7 | `EnforceCodeStyleInBuild`, `AnalysisLevel=latest`, `GenerateDocumentationFile` (needed for the unused-`using` rule; CS1591 off) and `NuGetAuditMode=all` in `Directory.Build.props`. `.editorconfig` sets about 20 rules to warning: formatting, unused `using`s and members, modifier order, and naming (`_camelCase` private fields and constants, `I` interfaces). Generated migrations are excluded. `dotnet format` fixed about 400 files; the rest were fixed by hand. ✔ whole solution builds with 0 warnings. |
| **`DELETE /api/handling-contracts/{id}` had a handler but no route,** so the WebApp's deactivate button failed. | Part of #13 (Scanner 22) | Mapped in `AirlineHandlingContractEndpoints.cs`. ✔ builds. |
| **Scanner WebApp sent one fixed tenant (`Scanner:TenantId`, default `ayt`) for every user.** | Scanner N-6 | The login page asks for the airport code. Login, refresh and logout send it in `X-Tenant-Id`, it is kept in the sign-in cookie, and the fixed setting is removed. Signed-in calls carry the tenant in the token. ✔ builds, Scanner tests pass; not run in a browser. |

---

## 1. Build, tests and diagnostics

| | 2026-12-02 | 2026-12-03 |
|---|---|---|
| Projects that build | all (0 errors, 0 warnings) | all 40 (0 errors, 0 warnings), with code style enforced since M7 ✔ |
| Compiler and analyzer messages | 97 info | 126 info ✔ |
| Tests | 6 projects, all pass | 6 projects, all pass: Architecture 6, Fids 63, Flight 18 + 1 skipped, Gateway 12, Scanner 44 (8 new enum checks), TextMessageParser 240 ✔ |

The 126 info messages: `CA1861` 86 (constant arrays passed as arguments; most are in the regenerated migrations), `CA1862` 17 (case-insensitive string comparison), `CA1822` 12 (could be static), `CA2026` 4, `CA1869` 2, `SYSLIB1045` 2, and one each of `ASP0027`, `CA1068` and `CA1859`. The increase comes from the five regenerated `InitialCreate` migrations. None blocks anything.

The skipped Flight test is the PostgreSQL outbox test; it runs only when `AERO_TEST_POSTGRES` is set.

---

## 2. What changed since 2026-12-02

- **Tenant catalog:** tenant connection strings and other settings live in the tenant catalog (`Tenant`, `TenantInterface`, `TenantInterfaceSetting`), encrypted with `Tenancy:EncryptionKey`. `TenantStore` caches the decrypted settings for 5 minutes. `IInterfaceSettingsManager` is gone.
- **Migrations:** every service's migrations were reset to one `InitialCreate`. Each migrations program resolves its DbContext from DI in a scope per tenant and skips tenants without a connection string.
- **TextMessageParser:** split into Domain, Contracts, Application, Infrastructure and Api. The API is multi-tenant (`X-Tenant-Id`, `ITenantEndpoints`), and the background processor works through every active tenant that has a text parser database.
- **Scanner:** multi-tenant (tenant from the token, `X-Tenant-Id` for the anonymous auth calls). Cross-company access is now checked for flights, bags, containers and the dashboard (`CompanyScope`, `OwnedBy`), with tests that run the real filters.
- **Flight:** new flights default to type `J`. Ids are assigned before events are built, so created events carry the right id, and deleted flights publish a deleted event.
- **FIDS:** the singleton registries and the signage reader look the tenant up by id instead of using a root `ITenantContext` that was never set.
- **Logging:** every service puts per-tenant work in a `Tenant {TenantId}` log scope, and the consoles print scopes.
- **Build and CI:** .NET 11 Docker images, CI builds every project, dead Flight csproj entries removed, stale docs refreshed. The AppHost starts every service again.
- **Telemetry:** every service traces its SQL commands with Npgsql OpenTelemetry (tenant databases only; the catalog opts out) and the AppHost Postgres logs statements slower than 200 ms.

---

## 3. Fix these first (High and Medium)

| # | Problem | Severity, category | Where | Report |
|---|---|---|---|---|
| 1 | **Scanner.Api does not start if any one active tenant has no `SCANNER.ConnectionString`, has the Scanner interface disabled, or has a database it cannot reach.** The startup seeding loop has no per-tenant error handling. ✔ | High, Bug | `Scanner.Api/Program.cs:87-103` | Scanner N-1 |
| 2 | **`scanner-api` signs tokens with the development key committed in the repository.** The AppHost passes it no `Jwt__Key` and no seed password. Scanner is multi-tenant now, so anyone with the repository can make an Admin token for any tenant. ✔ | Medium, Security | `Aero.AppHost/AppHost.cs:102-107` | Security N3 |
| 3 | **No login brute-force protection.** No service limits login attempts or locks accounts; the gateway's general limit is 300 requests a minute per address, and the services can be called directly. Unknown users skip password hashing, so response times reveal valid user names. | High, Security | Shared auth endpoints | Security H5 |
| 4 | **Every service holds every tenant's credentials for every interface.** Each service decrypts and caches all of them, and they all use the PostgreSQL superuser from the catalog connection string. The anonymous TextMessageParser API holds the Flight, FIDS and Scanner credentials too. | Medium, Security | `TenantStore`, tenant provisioning | Security N8, M8 |
| 5 | **The Flight API's DbContext no longer splits queries.** The flight list and the delete handlers (7-8 `Include`s) now run as one join per query, returning one row per combination of child rows. ✔ | Medium, Performance | `Flight.Infrastructure/DependencyInjection.cs:39` | Flight N-1, H8 |
| 6 | **The FIDS board load runs once per process per tenant and flight type.** When the tenant-local date changes, the new "tomorrow" is never loaded, so flights that get no RabbitMQ update never appear. | Medium, Bug | `Fids.Application/Flights/FlightBoardBootstrapper.cs:33,45-56` | FIDS N-1 |
| 7 | **FIDS drops flight updates on a transient error** (nack without requeue, no dead-letter queue), and the singleton registries reuse the first caller's cancellation token. | Medium, Bug | `FlightUpdatesConsumer`, the FIDS registries | FIDS M3, N-2 |
| 8 | **Resource-count rules add duplicate resources on every update,** and an unknown inbox message type stays pending for ever and blocks the inbox. | High, Bug | Flight rule engine, inbox processor | Flight H1, H7 |
| 9 | **A tenant without an enabled FLIGHT setting gets a 500 on every Flight API call, and the RabbitMQ consumer requeues its messages in an endless loop.** | Medium, Bug | Flight tenancy | Flight N-2 |
| 10 | **`textmessageparser-migrations` waits for the tenant migrations to start, not to finish,** so it can run before any tenant exists and migrate nothing. ✔ | Medium, Bug | `Aero.AppHost/AppHost.cs:41` | Scanner N-4 |
| 11 | **Existing development databases will not match the reset migrations.** The history table names and the database names changed, and nothing says that the `aeroflight-postgres-data` volume must be dropped. The tenant catalog also uses a different history table at design time than at runtime. [unconfirmed] | Medium, Docs/Bug | README, `Aero.Tenant.Migrations` | Structure N-3, N-4 |
| 12 | **Access tokens stay valid for up to 8 hours** after a password change, reset or deactivation (Flight and FIDS). | Medium, Security | Shared token service | Security N15 |
| 13 | **The WebApp calls routes that do not exist** (`/api/bags`, `DELETE /api/hht/{id}`; `DELETE /api/handling-contracts/{id}` is now mapped), airport admins get a 403 on handling contracts, and the client turns these errors into empty lists. | Medium, Bug | `Scanner.WebApp` API clients | Scanner 22, N-3 |
| 14 | **Two TextMessageParser "reproduction, skipped" tests lost their `Skip` and now pass with empty bodies.** ✔ | Medium, Best practice | `TextMessageParser.Api.Tests/Processing/ProcessingTests.cs:14-18,64-68` | Scanner N-2 |

## 4. Still open, grouped by kind

Full detail, with file and line for each, is in the status reports.

**Bugs (Low)**
- TextMessageParser parser defects: a `.U` line with an empty field throws, `.W` field 4 is stored unchecked into a 10-character column, `.I` is parsed but never mapped (Scanner 4, 5, 14).
- The Scanner message handlers (BSM, BCM, BUM, CHG, DEL) only log or throw `NotImplementedException`.
- Company deactivate does nothing; user creation is two saves with no transaction.
- FIDS: an unknown tenant on the token API gives a 500 and makes the board hub throw; a deactivated tenant's screens keep working from cache (FIDS N-3, N5, M8).
- Flight: the seasonal job stops at its first failing candidate; an unknown flight type code gives a 500; the HTTP resilience handler retries POST, PUT and DELETE.

**Security (Low)**
- `ExtraClaims` has no deny-list for reserved claim types; the validation filter passes silently when no validator exists; FIDS logout has no antiforgery check.

**Best practice and maintainability**
- Application projects still use EF Core directly; the architecture tests only check project references.
- `Directory.Build.props` settings are still repeated per project (style analysis is now enforced, see M7 above).
- The TextMessageParser migrations README gives an `INSERT` with the wrong migration id and table name, and describes the old single-database setup. `src/Flight/.claude` and the notes in `docs/*.md` still use `AeroFlight.*` paths.
- Tests: most source-guard tests check text, not behaviour; login, permissions and flight create/update have little coverage.

**By design (your decisions, not counted as problems)**
- The TextMessageParser endpoints are anonymous and only need `X-Tenant-Id`. The structure report lists this as N-1 (High) because that agent was not told about the decision. If the API is reachable through the gateway from outside, this is still worth revisiting.
- The shared audit endpoint is open to all Scanner roles.
- The old Flight JWT key in git history is not rotated.

**Information**
- 126 analyzer messages at info level (section 1). The largest group, `CA1861`, is in generated migration code and can be ignored there.
- Structure NEW-5 (`ILoginClaimsProvider` takes the Domain `User`) is a note, not a problem: no action needed.

---

## 5. Suggested order

1. **Startup and data correctness:** Scanner startup seeding (#1), the TextMessageParser migrations start order (#10), the volume note and history tables (#11), the tenant without a FLIGHT setting (#9).
2. **Security:** the Scanner signing key in the AppHost (#2), login limiting and lockout (#3), token revocation (#12), least-privilege database users per service (#4).
3. **FIDS reliability:** the daily board reload (#6), requeue or dead-letter for flight updates and per-call cancellation in the registries (#7).
4. **Flight correctness and performance:** split queries (#5), resource-count rules and the inbox (#8).
5. **Scanner WebApp routes** (#13), then the parser defects and message handlers.
6. **Tests:** restore the skipped tests (#14), then cover login, permissions and flight create/update.
