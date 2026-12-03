# Aero

Airport operational database and flight information system. Several .NET services share one tenant
catalog and talk to each other through RabbitMQ and a gateway.

## Layout

```
Aero.slnx  global.json  Directory.Build.props  Directory.Packages.props
.config/dotnet-tools.json      dotnet-ef (run `dotnet tool restore`)
.github/workflows/ci.yml
docs/                          architecture notes, message examples, review notes
src/
  Aspire/        Aero.AppHost, Aero.ServiceDefaults
  Gateway/       Aero.Gateway                     YARP reverse proxy in front of the APIs
  Shared/        Aero.Shared.{Domain,Contracts,Application,Infrastructure,WebUtilities}
  Flight/        Aero.Flight.{Domain,Contracts,Application,Infrastructure,Api,Web,Migrations}
  Fids/          Aero.Fids.{Domain,Contracts,Application,Infrastructure,Web,Migrations}
  Scanner/       Aero.Scanner.{Domain,Contracts,Api,WebApp,Mobile,Migrations}
  TextMessageParser/  Aero.TextMessageParser.{Api,Application,Contracts,Domain,Infrastructure,Migrations}
  Tenancy/       Aero.Tenant.Migrations
tests/
  Aero.Architecture.Tests   layering rules, read from the .csproj reference graph
  Aero.Flight.Tests  Aero.Fids.Tests  Aero.Scanner.Tests  Aero.Gateway.Tests  Aero.TextMessageParser.Api.Tests
```

## Layering

```
Domain, Contracts  <-  Application  <-  Infrastructure      hosts (Api, Web, Gateway) wire them together
```

- Application never references Infrastructure. Data access goes through interfaces defined in
  Application, such as `IDataStoreContext`, `IFidsDbContext` and `IFlightDbContext`.
- Infrastructure implements those interfaces and registers itself with `AddFidsInfrastructure()` and
  `AddFlightInfrastructure()`.
- `Aero.Architecture.Tests` fails the build if this direction is reversed, or if the Gateway or a Web
  front end ends up depending on an Infrastructure project.

## Running locally

Start `src/Aspire/Aero.AppHost`. It brings up PostgreSQL, RabbitMQ, the migrations, and the Flight, Fids,
Scanner and TextMessageParser services, plus the gateway (`api-gateway`) and `scanner-webapp`.

The gateway only routes and rate limits; each service validates its own tokens. `/api/**` goes to `scanner-api`
(`/api/textmessages` and `/api/parsedmessages` to `textmessageparser-api`), `/flight/**` to `flight-api` and
`/fids/**` to `fids-service`, with the prefix removed. Calls to `textmessageparser-api` name their tenant in
the `X-Tenant-Id` header; its background processor works through every active tenant that has a text parser
database.

The AppHost reads these parameters from its user secrets: `postgres-password`, `rabbitmq-password`,
`seed-admin-password`, `seed-normal-password`, `seed-readonly-password`, `tenancy-encryption-key`
(base64, 32 bytes), `fids-jwt-key` and `flight-jwt-key`. The two JWT keys must be at least 32 bytes long.

## Database migrations

```
dotnet tool restore
dotnet ef migrations add <Name> --project src/Flight/Aero.Flight.Migrations --context AeroFlightDbContext
```

Each `*.Migrations` project owns the migrations for its own context.

## Tests

```
dotnet test tests/Aero.Architecture.Tests
dotnet test tests/Aero.Flight.Tests
dotnet test tests/Aero.Fids.Tests
dotnet test tests/Aero.Scanner.Tests
dotnet test tests/Aero.Gateway.Tests
dotnet test tests/Aero.TextMessageParser.Api.Tests
```

## Known issues

- Scanner is multi tenant: each tenant has its own `<tenantId>_scanner` database, found through the tenant catalog. It uses the Shared identity model (users, roles, permissions, tokens) plus a Scanner-owned
  `ScannerUserProfile` for the company link. Schemas are created by `Aero.Scanner.Migrations`, which must run
  before `Scanner.Api`; the AppHost does this.
- `Aero.Scanner.Mobile` (MAUI) is not built by CI.
- Open review findings are listed in `docs/review/REVIEW-REPORT.md`.
