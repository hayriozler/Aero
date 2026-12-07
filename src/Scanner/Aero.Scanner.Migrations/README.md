# Aero.Scanner.Migrations

EF Core migrations for `AeroScanDataContext`. Scanner is multi tenant: every tenant in the tenant catalog gets its own Scanner database, named `<tenantId>_scanner` and created on the same server as the catalog. Schemas: `identity`, `audits`, `references`, `ops` (flights, passengers, bags, containers and reconciliations). The history table is `references.MigrationHistory`, the same place Scanner.Api expects it.

For each active tenant this project stores the database's connection string (encrypted) as the interface setting `Scanner.ConnectionString` in the tenant catalog, creates the database if needed and applies the migrations. Scanner.Api reads that setting per request, so run this project after `Aero.Tenant.Migrations` (which creates the tenants) and before `Scanner.Api`. The AppHost does that.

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

Needs `ConnectionStrings:tenant` and `Tenancy:EncryptionKey` (command line, user secrets or environment variables).

```
dotnet run --project src/Scanner/Aero.Scanner.Migrations -- "--ConnectionStrings:tenant=Host=localhost;Database=tenant;Username=postgres;Password=<password>" --Tenancy:EncryptionKey=<base64>
```

Running it again is safe: it reports that each database is up to date.

## Seeding

Roles, permissions, companies and reference data are seeded by Scanner.Migrations on every run, for every active tenant (`DataSeedService`). Initial users are created only when `Seed:AdminPassword (the AppHost passes it as `Seed__AdminPassword`)` is configured, and dummy flights only in the Development environment.

## Tenant selection

Signed-in calls carry the `tenant` claim of the access token. Login and refresh name the tenant in the `X-Tenant-Id` header; Scanner.WebApp sends `Scanner:TenantId` (default `ayt`).
