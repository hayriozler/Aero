# Aero: solution and folder structure review

Scope: static, read-only review of the working tree (mid-restructure, uncommitted). Nothing was built, restored or run, so any statement about build behaviour is marked **(inferred)**. No secret values are reproduced.

## 1. Current layout

```
Aero/
  Aero.slnx, Directory.Build.props, Directory.Packages.props
  .editorconfig, .gitignore, .dockerignore, README.md
  Host/                 Aero.Host.csproj (Aspire AppHost)
  ServiceDefaults/      Aero.ServiceDefaults.csproj
  Gateway/              Aero.Gateway.csproj, Dockerfile
  Shared/               Aero.Shared.{Domain,Contracts,Application,Infrastructure,WebUtilities}
  Flight/               Aero.Flight.{Api,Application,Contracts,Domain,Infrastructure,Web}  (csproj: Aero.Flights.*)
                        AeroFlight.{Application,Contracts,Domain}/   (obj only, leftovers)
                        CLAUDE.md, .claude/, 3 design docs, MigrationCommands.ps1
  Fids/                 Aero.Fids.{Domain,Contracts,Application,Infrastructure,Web}
  Scanner/              Aero.Scanner.{Api,Domain,Shared,WebApp,Mobile}
  TextMessageParser/    Aero.TextMessageParser.{Api,Api.Tests}
  Migrations/           Aero.{Flight,Fids,Tenant,TextMessageParser}.Migrations/
                        + the old monolithic Aero.Migrations.csproj and its files in the same folder
  Aero.Host/            untracked Aspire AKS starter template (4 projects, net10.0)
```

34 csproj files are on disk, 29 are in `Aero.slnx`. The five not listed are `Migrations/Aero.Migrations.csproj` and the four under `Aero.Host/`. Every path in the slnx has a matching file in the list of projects on disk.

## 2. Findings

Effort: S = under 1 hour, M = half a day to a day, L = several days.

### High

| # | Finding and evidence | Why it matters | Recommended change | Effort |
|---|---|---|---|---|
| H1 | **`node_modules` is committed.** 1,372 of 2,898 tracked files are under `Scanner/Aero.Scanner.WebApp/node_modules/`. `.gitignore` has no `node_modules/` entry. | Repository bloat, platform-specific files, noisy diffs. `package-lock.json` already pins versions. | Add `node_modules/` to `.gitignore`, `git rm -r --cached` the folder, use `npm ci`. History rewrite is optional. | S |
| H2 | **Credentials in tracked files.** `Flight/Aero.Flight.Api/appsettings.json:10` (JWT `Key`, non-empty, 62 characters); `Migrations/AirportDesignTimeDbContextFactory .cs:12`, `Migrations/FidsDesignTimeDbContextFactory.cs:12`, `Migrations/TenantDesignTimeDbContextFactory.cs:13` (connection string with password); `Scanner/Aero.Scanner.Mobile/appsettings.json:4` (`ExitPassword`, short). | They are in git history. `Flight/CLAUDE.md` itself says secrets must never be committed. `Host/AppHost.cs` injects `Jwt__Key` for FIDS but not for `flight-api`. | Rotate the values, move the JWT key to an Aspire secret parameter as FIDS does, delete the legacy factories (H4). Treat the mobile exit password as a device setting. Whether these are real production values was not checked. | S-M |
| H3 | **Untracked template tree `Aero.Host/`.** `Aero.Host/README.md` is the "Aspire AKS starter" template text; sample weather API, Redis, Azure AKS; net10.0; inline package versions. Not in the slnx and not ignored. | `git add .` would commit it. Its name collides with `Host/Aero.Host.csproj`, and `Aero.Host.ServiceDefaults` duplicates `Aero.ServiceDefaults`. It inherits the root props with CPM on and has no local override, so its versioned `PackageReference` items should fail restore with NU1008 **(inferred)**. | Delete it, or move it outside the repo. If AKS deployment is wanted, copy only the needed parts of its `AppHost.cs` into `Host/`. Confirm with the owner first, as it may be work in progress. | S |
| H4 | **The old migrations project is still there.** `Migrations/Aero.Migrations.csproj` (net10.0, not in slnx, no `ProjectReference`) plus tracked `Program.cs`, three design-time factories, `Interceptors/`, `Options/`, `Seeders/`, `Migrations/{Airport,Fids,Tenant}/`, `appsettings.json`, `obj/`. The four new projects are subfolders of the same directory. | Two copies of the seeders (`CsvReader`, `SeedAuditInterceptor`, `SeedOptions` exist twice or more) and two migration histories. The old project's default globs would pick up the new projects' sources; only `Aero.TextMessageParser.Migrations` is excluded. It can no longer compile **(inferred)**. | After confirming no database still depends on the old migration IDs, delete every file directly belonging to the old project. | S (M if existing databases need a baseline) |
| H5 | **`Gateway/Dockerfile` is stale.** It copies and publishes `AeroGateway/AeroGateway.csproj` (does not exist), uses `aspnet:10.0` / `sdk:10.0` images for a net11.0 project, entry point `AeroGateway.dll`, and does not copy the referenced `ServiceDefaults` / `Shared` project files before restore. | The image cannot be built. | Fix paths, tags and entry point, or delete it and use SDK container publish. | S |
| H6 | **Test coverage is one project.** Only `TextMessageParser/Aero.TextMessageParser.Api.Tests` (24 .cs files). Nothing for Flight (the largest module), Fids, Scanner, Shared, Gateway or migrations. `Flight/CLAUDE.md` describes unit, integration and functional tests as mandatory. | A restructure of this size has no regression net. | Start with Flight application/domain tests and one API smoke test per service; add architecture tests that enforce layering (M1). | L |
| H7 | **Orchestration is incomplete.** `Host/AppHost.cs` starts neither the Gateway, `Scanner.Api` nor `Scanner.WebApp`. `Gateway/appsettings.json` lines 76-97 use fixed `https://localhost:7001-7004` cluster addresses although the Gateway references service-discovery YARP. | Aspire run does not give a working system, and ports can drift. Intent not verified; may be unfinished restructure work. | Add the three resources to the AppHost and use service-discovery names in the cluster addresses. | M |

### Medium

| # | Finding and evidence | Why it matters | Recommended change | Effort |
|---|---|---|---|---|
| M1 | **Application depends on Infrastructure** in all three layered modules: `Aero.Fids.Application`, `Aero.Flights.Application`, `Aero.Shared.Application` each reference their Infrastructure project; `using Microsoft.EntityFrameworkCore` appears in 9, 58 and 22 files; the Shared and Fids ones carry it transitively or directly. `Aero.Flights.Infrastructure.csproj` grants `InternalsVisibleTo` to Application. | This is the reverse of the Clean Architecture that `Flight/CLAUDE.md` and `Reference-Data-and-Ops-Architecture.md` describe (Domain, Application, Infrastructure, Api). Application logic cannot be tested without EF. | Decide and write it down. Either (a) accept "handlers use DbContext directly" and drop the pretence (merge Application and Infrastructure or document it), or (b) define interfaces in Application and make Infrastructure reference it. (a) is cheaper and legitimate. | S to document, L to invert |
| M2 | **Heavy transitive dependencies in outer projects.** `Aero.Flights.Web` references `Aero.Shared.Application` (EF Core, Npgsql, Shared.Infrastructure) mainly for `Managers` (e.g. `_Imports.razor:10`), while the AppHost gives it only the API reference. `Aero.Gateway` references `Shared.Infrastructure` for `Services`. `Shared.Infrastructure` pulls in the ASP.NET Core framework (its own TODO comment). `Shared.WebUtilities` references Application, Domain and Infrastructure. `Flight.Migrations` references Flight Application and WebUtilities. | The UI and gateway ship the data layer; boundaries are easy to cross by accident. | Move UI-safe helpers (formatters, time zone, auth constants) into a small dependency-free project or into Contracts; trim the references. | M |
| M3 | **Contracts and Domain boundaries are uneven.** `Aero.Scanner.Shared` (the contracts project) references `Scanner.Domain` (14 `using ...Domain.Enums`), so `Scanner.WebApp` gets the domain. `Aero.Fids.Domain/Contracts/` (claim types) sits beside the `Aero.Fids.Contracts` project; `Aero.Flight.Domain/Contracts/` listed as empty. `Fids.Domain` does not use `Shared.Domain`, unlike Flight and Scanner. | "Contracts" means different things in different modules. | Rename `Scanner.Shared` to `Aero.Scanner.Contracts`, give it its own enums or accept the domain enum dependency explicitly; remove or rename the Domain `Contracts` folders. | M |
| M4 | **Folder, project and namespace names disagree in Flight.** Folders `Aero.Flight.*`, csproj/assembly/namespace `Aero.Flights.*`, but `Aero.Flight.Migrations` is singular and `DbContext` is `AeroFlightDbContext`. Gateway, Host, ServiceDefaults folders have no `Aero.` prefix. | Every path has to be typed from two spellings; the slnx mixes both on each line. | Pick one (`Aero.Flight.*` matches folder, module and migrations; `Aero.Flights.*` matches most namespaces, so it is less code churn). Do it now, during the restructure. Update `AppHost.cs` paths. | M |
| M5 | **Broken or dead entries in Flight csproj files.** `Aero.Flights.Domain.csproj:4` `InternalsVisibleTo` names `AeroFlight.Infrastructure` (no such assembly). `Aero.Flights.Infrastructure.csproj` has `<FrameworkMetadata Include="Microsoft.AspNetCore.App" />` and `<ProjectMetadata ...AeroFlight.*>` items pointing at paths that do not exist; these item names are not standard MSBuild and likely do nothing **(inferred)**. | Looks like configuration but is not; the intended grant or framework reference is missing. | Delete them, or replace with real `FrameworkReference` / `InternalsVisibleTo` if needed. | S |
| M6 | **`Directory.Build.props` is not the single source.** Most projects repeat `TargetFramework`, `Features`, `Nullable`, `ImplicitUsings`; Gateway and Scanner.WebApp repeat `TreatWarningsAsErrors`; `Scanner.WebApp` pins `LangVersion` 13 against a root of `latest` on net11.0. | Drift. The LangVersion pin hides newer language features in one project only. | Remove duplicates and the pin; keep only real differences (SDK, OutputType, Mobile TFM). | S |
| M7 | **Style and analysis are barely enforced.** `.editorconfig` has one rule (file-scoped namespaces, `:warning`). No `EnforceCodeStyleInBuild`, so IDE style rules are not applied at build. No `AnalysisLevel`. `NuGetAuditMode` is `direct`. | The warnings-as-errors policy does not cover style; vulnerable transitive packages go unreported. | Add `EnforceCodeStyleInBuild`, naming and whitespace rules, `NuGetAuditMode=all`. Expect new errors, so do it after the restructure. | M |
| M8 | **Central package list has dead and odd entries.** Unreferenced by any in-scope csproj: `Microsoft.AspNetCore.Authorization`, `Microsoft.Extensions.Configuration`, `...DependencyInjection.Abstractions`, `...Logging.Abstractions`, `...Options`, `Microsoft.VisualStudio.Azure.Containers.Tools.Targets` (preview), `Microsoft.EntityFrameworkCore.Tools`, `...Relational`, `...InMemory` (10.0.14 beside EF 11), `Bogus`, `Serilog.Sinks.Console`, `Serilog.Sinks.File`, `CommunityToolkit.Mvvm`. `Aspire.Npgsql.EntityFrameworkCore.PostgreSQL` is 13.6.5 while other Aspire packages are 17.0.0 (check whether a matching version exists; not verified). | Misleading and invites version skew. | Prune; add `$(AspireVersion)`, `$(EfCoreVersion)`, `$(OpenTelemetryVersion)` variables; consider `CentralPackageTransitivePinningEnabled`. No inline versions or `VersionOverride` exist in in-scope projects (good). | S |
| M9 | **No `global.json`, no `.config/dotnet-tools.json`.** The solution targets net11.0 with `runtime-async`, and docs use `dotnet ef`. | SDK and `dotnet-ef` versions differ per machine. | Add `global.json` (`rollForward: latestFeature`) and a tool manifest with `dotnet-ef` matching EF 11. | S |
| M10 | **No CI definition found** (no `.github/`, no pipeline YAML outside `node_modules`). It may live outside the repo. | Nothing checks the build or tests. | Add a build and test workflow. The MAUI project needs the Android workload, so use a solution filter without it for the server build **(inferred)**. | M |
| M11 | **Stale documentation.** Root `README.md` is a UTF-16 file containing only the heading. `Flight/CLAUDE.md`: `AeroFlight.*` names, `src/` and `tests/` that do not exist, `AeroFids.Service`, ".NET 10", "FIDS has no own database" (there is `FidsDbContext`), only two applications. `Aero.TextMessageParser.Migrations/README.md` cites migration `20261108154257_InitialCreate` and ProductVersion 10.0.14; the folder now holds `20261127113015_InitialCreate` (11.0.0), so its "mark as applied" SQL is wrong. `Flight/MigrationCommands.ps1` uses an old absolute path, `src/AeroFlight.Migrations` and the old output layout. `Flight/Reference-Data-and-Ops-Architecture.md` and `.claude` files use `AeroFlight.*` names. | New developers and AI assistants are actively misled; the SQL could corrupt migration history. | Write a real root README (UTF-8): modules, how to run, secrets needed. Move `CLAUDE.md` to the root and update it. Delete the script; fix the migrations README. | M |
| M12 | **Other tracked files that should not be.** `Flight/.claude/scheduled_tasks.lock` (session artefact); `Flight/Aero.Flight.Web/Program.cs.bak` (one comment line). `.gitignore` lacks `*.bak`, `*.lock` for `.claude`, `.claude/settings.local.json` (ignored today only by a user-level global ignore), `node_modules/`. | Noise; local settings could be committed from another machine. | Remove from the index and extend `.gitignore` (or start from `dotnet new gitignore`). | S |

### Low

| # | Finding and evidence | Recommended change | Effort |
|---|---|---|---|
| L1 | Leftover folders containing only `obj/`: `Flight/AeroFlight.{Application,Contracts,Domain}`. Orphan `Gateway/AeroGateway.csproj.user`. `Migrations/obj` holds assets for `AeroFlight.Migrations`. A `TestResults/after.trx` is on disk (ignored). | Delete locally. | S |
| L2 | File names with an invisible U+200E: `Scanner/Aero.Scanner.Api/Extensions/HttpContextClaimsExtensions*.cs`, `Shared/Aero.Shared.Infrastructure/Extensions/EntityTypeBuilderAuditExtensions*.cs`. Trailing space before `.cs`: `Migrations/AirportDesignTimeDbContextFactory .cs`, `Scanner/Aero.Scanner.Api/Services/BaggageMessagesHandlers/BaggageChgMessageServiceHandler .cs`. | Rename. | S |
| L3 | Spelling and duplication: `OpsFlights/ParkPositiions`, `Metadatas/ArrvalBeltMetadata.cs`, `Metadatas/IMatadataMap.cs`; both `Application/Metadata/` and `Application/Metadatas/`; `DependencyInjections`; `EndPoints` (Shared.WebUtilities, Scanner.WebApp) vs `Endpoints` elsewhere; `AeroGateway.http`, `AeroFlight.Api.http`, `TextMessageParser.http` named inconsistently. | Fix while files are already moving. | S-M |
| L4 | Slnx "Solution Items" lists only the two props files. | Add README, `.editorconfig`, `.gitignore`, `global.json`, tool manifest. | S |
| L5 | `.gitattributes` is absent; git warns about LF/CRLF on `Directory.Build.props`. The parser test catalogue says one result depends on line endings. | Add `.gitattributes`. | S |
| L6 | `.dockerignore` excludes neither `TestResults` nor local `.claude` content. | Add them. | S |
| L7 | `Scanner.WebApp` uses `UserSecretsId` `aeroscan-webapp` (others are GUIDs); generated `wwwroot/app.gen.css` is tracked and the csproj has no target running the Tailwind build. Bootstrap, open-iconic, SignalR, vis-timeline are vendored in `wwwroot` of both Blazor apps. | Either build CSS in MSBuild/CI or document the manual step; consider LibMan; remove unused vendored assets (usage not checked). | S-M |
| L8 | `Aero.slnx` migration entries carry `Id` GUIDs on three of four projects; xunit is the 2.x line. | Cosmetic; no action needed now. | S |

## 3. Proposed target structure

Keep the module-first layout; it suits this solution. The main gains are separating source, tests and deployment, and making names match.

```
Aero/
  Aero.slnx  README.md  CLAUDE.md  global.json
  Directory.Build.props  Directory.Packages.props
  .config/dotnet-tools.json  .editorconfig  .gitignore  .gitattributes  .dockerignore
  .github/workflows/            (or the CI system in use)
  docs/                         architecture and message-example documents
  src/
    Aspire/        Aero.AppHost/  Aero.ServiceDefaults/
    Gateway/       Aero.Gateway/
    Shared/        Aero.Shared.{Domain,Contracts,Application,Infrastructure,WebUtilities}/
    Flight/        Aero.Flight.{Domain,Contracts,Application,Infrastructure,Api,Web}/
                   Aero.Flight.Migrations/
    Fids/          Aero.Fids.{...}/  Aero.Fids.Migrations/
    Scanner/       Aero.Scanner.{Domain,Contracts,Api,WebApp,Mobile}/
    TextMessageParser/  Aero.TextMessageParser.Api/  Aero.TextMessageParser.Migrations/
    Tenancy/       Aero.Tenant.Migrations/
  tests/
    Aero.Flight.Tests/  Aero.Fids.Tests/  Aero.Scanner.Tests/
    Aero.TextMessageParser.Api.Tests/  Aero.Architecture.Tests/
```

Notes:
- Moving migrations next to their module is optional; keeping a top-level `Migrations/` is also fine once the old project is gone.
- The `src/` move touches every relative `ProjectReference` and the string paths in `AppHost.cs` (these are not checked by the compiler). Do it as a dedicated commit after the current restructure is committed, or skip it. Tests, naming and cleanup matter more.

Suggested order: H1-H4 and M12 (cleanup), commit the restructure, H5/H7, M4/M5/M6, docs, tests.

## 4. Where the reference skills do not fit

- `project-structure` is oriented to NuGet libraries. SourceLink, package metadata and icon, `RELEASE_NOTES.md` parsing and version-bump scripts add nothing to a set of deployed applications. Its `global.json`, `.slnx`, central props and `src/`/`tests/` advice does apply.
- `package-management` says never to edit XML directly. That is reasonable for adding packages, but pruning entries and adding version variables in `Directory.Packages.props` requires editing it. A `nuget.config` with `<clear />` is optional here (single public feed assumed, not verified); lock files are not needed yet.
- `local-tools`: only `dotnet-ef` is evidently needed; do not add tools the repo does not use.

## 5. What is already done well

- `.slnx` format with solution folders that mirror the disk modules; no old `.sln` alongside.
- Central Package Management is on, labelled by area, and no in-scope project sets an inline version or `VersionOverride`.
- Root `Directory.Build.props` with nullable and warnings-as-errors.
- Module-first layout with consistent layer names; no project reference from any Domain project to Application or Infrastructure.
- Modules do not reference each other's internals: the one cross-module reference seen is `Fids.Web` to `Flight.Contracts`, which is the right seam.
- One migrations project per database, orchestrated with `WaitForCompletion` for most services, and secrets for Postgres, RabbitMQ, seeding and tenancy passed as Aspire secret parameters.
- Shared `ServiceDefaults` used by the web services.
- The parser test project is clean (inherits root settings, CPM) and has a written test catalogue.
- `bin/`, `obj/`, `.vs/`, `*.user` and `TestResults/` are not tracked.

## 6. Limits of this review

No build or restore was run. Source code was only sampled by search. Package versions were not checked against any feed. Findings about databases already deployed from the old migrations cannot be determined from the repository.
