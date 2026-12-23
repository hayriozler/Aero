# Flight: airport operational database and flight management

Read the root `CLAUDE.md` and `README.md` first. This file holds the rules that apply to the Flight module (`src/Flight`).

## Project overview

The Flight module is the AODB for airport operators. It manages the life of flight operations: scheduling, gate, belt and counter assignments, resource allocation, status updates and operational messages. It exchanges messages with external systems and with FIDS over RabbitMQ.

## Layout

```
src/Flight/
├── Aero.Flight.Domain/          # Entities (OpsFlight, ArrivalFlight, DepartureFlight, ...), metadata codes
├── Aero.Flight.Contracts/       # Requests, responses, RabbitMQ message contracts (records only)
│   ├── Outbound/  Inbound/      # Events published by Flight, messages consumed from outside
│   └── Topology/                # ExchangeNames, QueueNames, RoutingKeys, MessageHeaders
├── Aero.Flight.Application/     # ICommandHandler / IQueryHandler implementations, validators, scheduled jobs,
│                                # IFlightDbContext and the other interfaces Infrastructure implements
├── Aero.Flight.Infrastructure/  # EF Core context and configurations, interceptors, outbox, RabbitMQ (IMessageBus)
├── Aero.Flight.Api/             # Minimal API, one endpoint file per area, wired to the tenant route /{tenantId}/api/...
├── Aero.Flight.Web/             # Blazor Server operator UI (MudBlazor)
└── Aero.Flight.Migrations/      # EF Core migrations and seeders for AeroFlightDbContext
```

Namespaces equal project names (`Aero.Flight.*`). The base flight entity is `OpsFlight`; do not name a type `Flight`, it collides with the namespace.

Dependency direction: Domain and Contracts <- Application <- Infrastructure, with Api and Web wiring them together. Application never references Infrastructure. `tests/Aero.Architecture.Tests` enforces this.

## Messaging

All exchange, queue and routing-key names are constants in `Aero.Flight.Contracts/Topology`. Outbound events are written to an outbox in the same transaction as the change and dispatched by a job. Inbound messages are stored in an inbox and processed by a job. Look in `Aero.Flight.Contracts/Outbound` and `Inbound` for the message list; do not copy it into documents, it goes stale.

FIDS consumes the outbound flight events (`src/Fids`).

## Technology

- .NET 11, ASP.NET Core Minimal APIs, Blazor Server with MudBlazor
- Entity Framework Core with Npgsql (PostgreSQL), one database per tenant
- Custom `ICommandHandler<TCommand>` and `IQueryHandler<TQuery, TResult>`, no MediatR
- FluentValidation, Quartz for scheduled jobs, RabbitMQ.Client behind `IMessageBus`
- Orchestration with .NET Aspire (`src/Aspire/Aero.AppHost`); Flight depends on `Aero.ServiceDefaults`

## Package policy

All NuGet packages must be free and open source (MIT, Apache 2.0 or equivalent). No commercial or source-available licenses.

| Package | License | Purpose |
|---|---|---|
| RabbitMQ.Client | Apache 2.0 | RabbitMQ client |
| FluentValidation | Apache 2.0 | Input validation |
| Npgsql.EntityFrameworkCore.PostgreSQL | MIT | EF Core PostgreSQL provider |
| MudBlazor | MIT | Blazor UI components |
| Quartz | Apache 2.0 | Scheduled jobs |
| Serilog | Apache 2.0 | Structured logging |
| OpenTelemetry | Apache 2.0 | Tracing and metrics |
| xunit | Apache 2.0 | Test framework |
| Bogus | MIT | Fake test data |

Package versions live in `Directory.Packages.props` at the repository root. Project files use `<PackageReference>` without a `Version`. Check the license on NuGet.org or the project's repository before adding a package.

## Domain concepts

- **Flight:** one aircraft movement, an arrival or a departure, with an airline, flight number, route and scheduled, estimated and actual times. A flight with no type given is a scheduled passenger flight (type `J`).
- **Resource allocation:** assigning a gate, stand, check-in counter, baggage belt and so on to a flight for a time window.
- **Flight status:** free-form codes from the FlightStatus table (`flight_status.csv`); `SKD` is the default, `CNL` is cancelled and `INV` (invoiced) is final: nothing on an invoiced flight can change.
- **Rules:** tenant rules evaluated on flight changes (for example resource counts and defaults).
- **Movement message:** a raw operational message, stored read-only against a flight.

## Coding conventions

- Domain has no dependency on Application or Infrastructure.
- Use records for DTOs, message contracts and value objects; classes for entities and aggregates.
- Endpoints contain no business logic. They call an `ICommandHandler` or `IQueryHandler` through DI.
- Never return EF entities from an API. Project to response records inside the handler.
- Use `CancellationToken` on every async method.
- Prefer `IResult` returns in Minimal API endpoints, through `ApiResult`.
- No `async void`.
- No object mapping libraries. Build response records by hand in handlers.
- No comments unless the reason is not obvious and cannot be said through naming. One short line at most. No comment blocks and no XML docs on internal types.

## Testing

Tests live in `tests/Aero.Flight.Tests` and use xunit.v3. Cover domain logic, validators and handlers; keep unit tests free of I/O. When a handler needs a database, use the EF InMemory provider or a real PostgreSQL started for the test, and assert on database state. Domain and Application changes need tests. Run `dotnet test tests/Aero.Architecture.Tests` after changing any project reference.

## Configuration and secrets

- Configuration comes from `appsettings.json` plus environment variables. Use Aspire service discovery for service addresses and connection strings.
- Never commit secrets. The Flight API reads `Jwt:Key` from configuration; the AppHost passes it from its `flight-jwt-key` parameter.
- No `.env` files in the repository.

## Git commit conventions

- Subject line: 50 characters or fewer, imperative mood, no period. Example: `add flight status endpoint`
- No body unless the change is not obvious.
- Prefix with a type only when it helps: `fix`, `add`, `remove`, `update`, `refactor`, `test`, `chore`.
- Do not put ticket or issue numbers in the subject.

## What to avoid

- Commercial NuGet packages (Telerik, Syncfusion, DevExpress, AutoMapper 13+).
- MediatR, MassTransit and EasyNetQ. Use RabbitMQ.Client behind `IMessageBus`.
- Object mapping libraries (AutoMapper, Mapster).
- `Thread.Sleep` or blocking calls in async code.
- Static state or singletons that hold mutable shared state.
- Calling RabbitMQ.Client channel APIs from application code. Go through `IMessageBus`.
- God classes and God services.
- `dynamic`.
- Suppressing nullable warnings with `!` unless an invariant proves the value is never null.
- Comment blocks, multi-line comments and XML doc comments on internal code.
