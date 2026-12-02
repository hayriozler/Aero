# Aero solution review

Date: 2026-11-30. Scope: all 35 projects on disk (30 are in `Aero.slnx`), including the uncommitted changes.
**No code was changed.** The only new files are in this `review/` folder (untracked).

## How this was done

- Every project was built from scratch, with info-level analyzer messages captured.
- Five agents reviewed the code by reading it (no running). Their detailed reports, with file and line for each finding, are next to this file:

| Detailed report | Area |
|---|---|
| [structure.md](structure.md) | Solution and folder structure, build configuration |
| [flight.md](flight.md) | Flight (4 Critical, 10 High, 15 Medium) |
| [fids-gateway.md](fids-gateway.md) | FIDS and Gateway (3 Critical, 9 High, 11 Medium, 7 Low) |
| [scanner-tmp.md](scanner-tmp.md) | Scanner and TextMessageParser |
| [shared-security.md](shared-security.md) | Shared, Aspire, security (2 Critical, 7 High, 9 Medium, 10 Low) |
| [diagnostics.csv](diagnostics.csv) | Every compiler and analyzer message |

- Counts overlap: several problems were found by more than one agent.
- **✔** below means I checked it in the code myself. Everything else is an agent's finding that I have not re-checked.
- Reference material: [Aaronontheweb/dotnet-skills](https://github.com/Aaronontheweb/dotnet-skills) (commit 02ff3c2), read as guidance only. Nothing from it was installed or run.

---

## 1. Fix these first

| # | Problem | Where | Checked |
|---|---|---|---|
| 1 | **Any signed-in user can make themselves Admin.** Create user, update user, assign/remove role, create role and update role only require a login, not a permission. | `Flight.Api/Endpoints/Identities/{User,Role}Endpoints.cs`; same code in `Fids.Web` | ✔ |
| 2 | **Saving a role's permissions deletes them all.** The loop that adds the new ones is commented out. | `SetRolePermissionsCommandHandler` (Shared) | ✔ |
| 3 | **A JWT signing key is committed to git.** Your user secrets override it locally in Development; any other environment would use the committed one. | `Flight.Api/appsettings.json:10`; also credentials in the design-time DB factories and `Scanner.Mobile/appsettings.json:4` | ✔ (the first) |
| 4 | **Web apps call a service name that does not exist.** They use `https+http://api`; the AppHost resource is `flight-api`. | `Flight.Web/Program.cs:52-87`, `Fids.Web/Program.cs:101` | ✔ names; not run |
| 5 | **Nobody can sign in to FIDS.** No `/login` or `/logout` handler exists. | `Fids.Web` | ✔ |
| 6 | **No project sets a tenant's FIDS connection string or migrates per-tenant FIDS databases.** Only the legacy migrator did. | `Migrations/` | |
| 7 | **1,372 of 2,898 tracked files are `node_modules`.** `.gitignore` has no entry. | `Scanner.WebApp/node_modules` | ✔ |
| 8 | **Untracked Aspire starter template in `Aero.Host/`.** `git add .` would commit it. It does not build. | `Aero.Host/` | ✔ build fails |

Item 7 matters before your next commit, and item 8 too.

---

## 2. Problems in the work I did today

You should know these came from, or were carried over by, my changes:

- **Item 1 above:** I copied the unprotected user and role endpoints into `Flight.Api`.
- **FIDS auth endpoints do not work.** I reported the registrations as done, and FIDS does start, but an anonymous login resolves no tenant (500) and FIDS accepts no JWT.
- **Mixed-case usernames cannot log in to FIDS.** My login handler lower-cases the name; user creation does not, and only Flight's column is case-insensitive.
- **Refresh tokens:** my handler has no protection against two simultaneous refreshes and no reuse detection.
- **JWT settings are not validated at startup**, and `ExpiryMinutes` is ignored (tokens last 15 minutes). `Flight.Web` does not refresh, so users get 401 after 15 minutes.
- **I tested the Flight login through the API only**, not through the browser.

---

## 3. Build status

27 projects build. 8 fail:

| Project | Errors | Reason |
|---|---|---|
| `Scanner.Api` | 66 | Identity moved to `Shared` and Scanner was not migrated |
| `Scanner.WebApp` | 36 | Same cause, plus a missing reference to `Shared.Contracts` |
| `TextMessageParser.Api.Tests` | 2 | Uses the EF in-memory provider but no longer references its package ✔ |
| `Aero.Host.*` (4 projects) | NU1008 | Leftover template with inline package versions |
| `Migrations/Aero.Migrations.csproj` | NU1202 | Legacy project still on net10.0 |

**Scanner is not just missing `using` lines.** The shared `User`, `Role` and `Permission` have a different shape from what Scanner expects, so you need to decide whether Scanner adopts the shared model or keeps its own. The 13 causes are listed in [scanner-tmp.md](scanner-tmp.md).

---

## 4. Warnings and information messages

`Directory.Build.props` sets `TreatWarningsAsErrors`, so a normal build shows no warnings: they appear as errors. For this list that setting was turned off and code-style rules turned on, from the command line only.

### Warnings (14)

| Rule | Count | Where | Meaning |
|---|---|---|---|
| IDE0161 | 11 | `Fids.Application` | Block namespace; `.editorconfig` asks for file-scoped. A normal build does not report these. |
| CS0108 | 3 | `Scanner.Api` `AeroScanDataContext.cs:48-50` | `DbSet`s hide the base class sets |

### Information messages (90)

| Rule | Count | Mostly in | Meaning | Worth fixing? |
|---|---|---|---|---|
| CA1861 | 59 | Migrations 46, TextMessageParser 13 | Constant arrays re-allocated | No for generated migrations; exclude them |
| CA1822 | 9 | Scanner | Method could be static | Check: some look like methods that forgot to update state |
| IDE0028 | 6 | Shared, Flight, TMP | Simpler collection syntax | Optional |
| CA2254 | 5 | `Shared` `LoggerService` | Log template varies, so structured logging is lost | Yes; consider removing the wrapper and using `ILogger<T>` |
| SYSLIB1045 | 3 | Fids, Shared, TMP | Use generated regex | Optional |
| xUnit1004 | 3 | TMP tests | **Skipped tests** | Yes, find out why |
| CA1869 | 2 | Scanner Mobile, TMP | New `JsonSerializerOptions` per call | Yes |
| CA1068 / CA1859 / CA1860 | 1 each | Flight, TMP | Parameter order, concrete type, `Count` | Optional |

Only messages the configured analyzers emit are listed. Stricter analysis (`AnalysisLevel`) would report more.

### Packages

- No vulnerable or outdated packages in the 7 projects I sampled.
- `xunit` 2.9.3 is marked legacy (successor: `xunit.v3`).
- The agent found 13 unused entries in `Directory.Packages.props`.

---

## 5. Findings by area

### Flight (details: [flight.md](flight.md))
- Seasonal flight generation, the creator job and some inbound creates break the `FlightTypeCode` foreign key.
- Resource-count rules add duplicate rows on every update.
- Web role screens use a numeric role id that the API does not have.
- The HTTP resilience handler retries POSTs, so a slow create can happen twice.
- Deleting a flight publishes "updated"; there is no delete event. "Created" events carry no real flight id.
- An unhandled inbox message type blocks the queue after 20 rows.
- The flight list and Gantt load whole tables into memory.
- No tests. `Flight/CLAUDE.md` is out of date.

### FIDS and Gateway (details: [fids-gateway.md](fids-gateway.md))
- Gateway refers to authorization policies that are never defined, its paths and ports do not match the backends, its Dockerfile points to paths that do not exist, and the AppHost does not start it.
- Blocking `GetResult()` in the database factory can deadlock; pages can render before the tenant is set.
- Flight bootstrap calls a client-token endpoint that is not mapped, and runs again on each screen connect, overwriting live data.
- Null values shift resource statuses and display codes onto the wrong resource.
- Admin pages and write endpoints have no role checks; permissions are never seeded, so the guarded endpoints return 403.
- Queue messages can be lost; no scale-out; no tests.

### Shared and security (details: [shared-security.md](shared-security.md))
- No login rate limit or lockout.
- Changing or resetting a password keeps existing refresh tokens; empty new passwords pass because validators are missing.
- Account expiry dates are ignored.
- Exception messages are returned to callers; the slow-request threshold is always zero.
- CORS is open; PBKDF2 iteration count is low by current guidance.

### Scanner and TextMessageParser (details: [scanner-tmp.md](scanner-tmp.md))
- **Scanner, once it compiles:** `ScannerUser.Create` always throws; the EF model cannot work and has no migrations; login and authorization are broken end to end; "deactivate user" does nothing; fake data and fixed passwords are seeded on every start; one company can reach another's data.
- **TextMessageParser:** empty `.U` fields crash parsing; an invalid `.W` field fails the insert and is retried; parallel processing can reorder BSM and DEL messages; endpoints are anonymous; a BSM without `.F` is accepted with a blank flight.

---

## 6. Structure and best practice

Details and a proposed folder tree: [structure.md](structure.md).

**Against best practice**
- All three `Application` projects reference `Infrastructure`, so the layers point the wrong way; `Flight.Web` and `Gateway` pull in the data layer.
- Flight folders are `Aero.Flight.*`; projects and namespaces are `Aero.Flights.*`. This caused today's `Flight` namespace clashes.
- The legacy `Aero.Migrations.csproj` still sits above the four new migration projects.
- One test project for the whole solution, and it does not compile.
- No `global.json`, no `dotnet-ef` tool manifest, no CI definition.
- Settings from `Directory.Build.props` are repeated per project; `.editorconfig` is barely enforced.
- Root README is empty; `MigrationCommands.ps1` and one migrations README are outdated; `Program.cs.bak` and `scheduled_tasks.lock` are tracked.
- The AppHost does not start Gateway, `Scanner.Api` or `Scanner.WebApp`.

**Done well**
- `.slnx` organised by module.
- Central package management, with no inline versions in the real projects.
- Module-first layering and one migrations project per database.

---

## 7. Suggested order

1. **Before committing:** add `node_modules` to `.gitignore` and untrack it; delete or ignore `Aero.Host/`.
2. **Commit the restructure**, so later fixes can be reviewed on their own.
3. **Security:** permission checks, role permission save, committed keys (rotate them; they stay in git history), login rate limiting.
4. **Make it run:** service names, FIDS sign-in, FIDS tenant provisioning, Flight foreign key failures.
5. **Tests:** fix the existing project, then cover login, permissions and flight create/update.
6. **Scanner:** make the model decision, then fix.
7. **Cleanup:** legacy projects, naming, layering, docs. A move to `src/` and `tests/` is optional and best done alone.

## 8. Decisions I need from you

1. **Scanner:** adopt the shared identity model, or keep its own?
2. **FIDS:** cookie sign-in only, or also its own token API?
3. **Layering:** keep `Application` depending on `Infrastructure` (simpler), or invert it?
4. **Delete** `Aero.Host/` and the legacy migrator? Move FIDS tenant provisioning out of the latter first.
5. **Gateway:** is it still wanted?
