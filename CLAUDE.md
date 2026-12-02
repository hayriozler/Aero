# Aero

See `README.md` for the layout and how to run things. Rules to follow when changing code:

## Layering

- Dependency direction is Domain/Contracts <- Application <- Infrastructure. Application projects must
  never reference Infrastructure projects, directly or transitively.
- Application code uses interfaces (`IDataStoreContext`, `IFidsDbContext`, `IFlightDbContext`, the
  Shared service interfaces). Concrete EF contexts and services live in Infrastructure.
- Gateway, `Aero.Flight.Web` and `Aero.Scanner.WebApp` must not reference any Infrastructure project.
- `tests/Aero.Architecture.Tests` checks all of this. Run it after touching any `.csproj`.

## Naming

- Folders, project files and namespaces match: `src/Flight/Aero.Flight.Api` is `Aero.Flight.Api`.
- The Flight entity base class is `OpsFlight`. It is not named `Flight`, because `Flight` would clash
  with the `Aero.Flight` namespace.
- Use `ILogger<T>` directly. There is no logger wrapper.

## Build and verify

- `dotnet build` a single project or the host you are changing. `dotnet build Aero.slnx` builds
  everything and is expected to finish with 0 errors and 0 warnings.
- Warnings are errors (`Directory.Build.props`).
- After renaming an entity or changing the EF model, run
  `dotnet ef migrations has-pending-model-changes --project src/Flight/Aero.Flight.Migrations --context AeroFlightDbContext`
  and keep the snapshot and designer files consistent.
- The AppHost starts every service, including the gateway and the Scanner projects. The gateway holds no signing
  keys: each service validates its own tokens.

## Working tree

- The repository often has uncommitted work from several people and sessions. Never revert, stash or
  reset changes you did not make, and do not commit unless asked.
- Visual Studio or MSBuild node processes can lock directories on Windows and make `git mv` fail with
  "Permission denied". Close the IDE or stop the idle MSBuild nodes first.

## Docs

- Architecture notes and message examples are in `docs/`. `src/Flight/CLAUDE.md` and
  `src/Flight/.claude/` hold older Flight-specific guidance written for a previous layout, so check
  paths in them before relying on them.
