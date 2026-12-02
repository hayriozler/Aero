# Aero.Scanner.Migrations

EF Core migrations for `AeroScanDataContext` (Scanner.Api's database, connection string `aeroscan`). Schemas: `identity`, `audits`, `references`, `flights`, `bags`. The history table is `references.__MigrationsHistory`, the same place Scanner.Api expects it.

Scanner.Api does not create or migrate the schema itself. Run this project first; the AppHost does that (`scanner-migrations`, then `scanner-api`).

The project is a console application so it can both generate migrations (`dotnet ef`) and apply them.

## Add a migration

Run from the solution root. Build first: `--no-build` uses the last build output, and a stale build produces a wrong migration.

```
dotnet build src/Scanner/Aero.Scanner.Migrations
dotnet ef migrations add <Name> --project src/Scanner/Aero.Scanner.Migrations --output-dir Migrations --no-build
```

The design-time factory needs no database. Check the result with:

```
dotnet ef migrations has-pending-model-changes --project src/Scanner/Aero.Scanner.Migrations --no-build
```

## Apply migrations

The connection string is read from, in order of precedence, the command line, the user secrets and the environment variables.

```
dotnet run --project src/Scanner/Aero.Scanner.Migrations -- "--ConnectionStrings:aeroscan=Host=localhost;Database=aeroscan;Username=postgres;Password=<password>"
```

The same value can be set as `ConnectionStrings__aeroscan`. Running it again is safe: it reports that the database is up to date.

## Seeding

Roles, permissions, companies and reference data are seeded by Scanner.Api on every start (`DataSeedService`). Initial users are created only when `Seed:InitialPassword` is configured, and dummy flights only in the Development environment.
