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
                 Aero.Shared.Messaging{,.Infrastructure}: message inbox, used by the BRS
  Flight/        Aero.Flight.{Domain,Contracts,Application,Infrastructure,Api,Web,Migrations}
  Fids/          Aero.Fids.{Domain,Contracts,Application,Infrastructure,Web,Migrations}
  Scanner/       Aero.Scanner.{Domain,Contracts,Api,WebApp,Mobile,Migrations}
  TextMessageParser/  Aero.TextMessageParser.{Api,Application,Contracts,Domain,Infrastructure,Migrations}
  Tenancy/       Aero.Tenant.Migrations
tests/
  Aero.Architecture.Tests   layering rules, read from the .csproj reference graph
  Aero.Flight.Tests  Aero.Fids.Tests  Aero.Scanner.Tests  Aero.Gateway.Tests  Aero.TextMessageParser.Api.Tests
  Aero.Shared.Messaging.Tests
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
(`/api/textmessages`, `/api/parsedmessages`, `/api/parsedflights` and `/api/flightevents` and `/api/arrivalbaggageevents` to `textmessageparser-api`), `/flight/**` to `flight-api` and
`/fids/**` to `fids-service`, with the prefix removed. Callers of `textmessageparser-api` first get a client token
from `POST /api/textparser-auth/client-token` (body `clientId` and `clientSecret` of one of the tenant's client apps,
header `X-Tenant-Id`), then send it as `Authorization: Bearer`; the token carries the tenant. Its background
processor works through every active tenant that has a text parser database.

The BRS data exchange (`scanner-data-exchange`) polls `textmessageparser-api` for baggage events and flight events (BCM FOM / FCM) and
brings them into the BRS database; `scanner-api` has the same typed client registered. Both log in as the `Aero.Scanner.Client` app
with the AppHost parameter `scanner-client-secret` (`TextMessageParser__ClientSecret`); the address is `TextMessageParser:BaseUrl`
(default: the Aspire service name). Without the secret the poller stays idle and logs a warning.

An event is first stored in the inbox of the tenant's BRS database (`messaging.InboxMessages`) and then acknowledged, so
`ConsumedAt` at the parser means "accepted by the BRS". The data exchange applies the inbox in order, per flight and date. An event
whose flight or bag is missing waits for it and expires 7 days after the flight date; one that fails 8 times is marked Dead.
Settings are in the section `Inbox` (processed and skipped messages are deleted after 30 days, expired after 30, dead after 90;
the payloads hold passenger names). `TextMessageParserSource:UseInbox = false` goes back to applying events directly, where a
missing flight or bag drops an event after 24 hours. Run `Aero.Scanner.Migrations` before starting `scanner-api` or the data exchange.

The RabbitMQ flight updates of Aero Flight go through the same inbox (`Source` `aodb`): an update is acknowledged once it
is stored, and one that fails is tried again before any later one of that tenant, until it is marked Dead. The order is kept with one
instance of the data exchange. The REST load at startup and `/api/flight-interface` apply flights directly.

The RabbitMQ consumers of Flight (inbound messages), FIDS (flight and metadata changes) and the Scanner (flight updates) share one
base (`RabbitMqConsumer`). A tenant's messages are handled in order and tenants do not wait for each other. A failing message is
tried again after 1, 5 and 30 seconds and then moved to the queue `{queue}.dead`, as is one without a tenant or of an unknown one.
After 3 such messages of a tenant in a row, its further ones go there untried, with one trial every 30 seconds. Headers of a dead
message: `tenant`, `x-original-routing-key`, `x-error` (exception type only), `x-attempts`. To deliver one again, move it back to
its queue (for example with the shovel plugin of the management UI); nothing does that by itself, and the dead-letter queues are
not purged. The queues themselves are declared as before, so an existing broker needs no change.

Inbox operations (`scanner-api`, administrators, the inbox of the own tenant): `GET /api/inbox/summary` (count and oldest age
per status), `GET /api/inbox/messages?status=Dead` (also `source`, `type`, `afterId`, `limit`), and
`POST /api/inbox/messages/{id}/requeue` or `POST /api/inbox/requeue` with `{"ids":[...]}` for dead and expired messages.
A message that changes bags (BSM, BSM CHG, BSM DEL, BUM) and a flight update are refused with 409 until the request confirms it
(`?confirm=true`, or `"confirm": true` in the body); a bulk call with one such message then requeues nothing. No
response carries a payload, and errors are kept as exception types without their message text. Handheld scan records are not
shown and cannot be requeued. A requeued message is applied as if it were new: an old BSM, delete or unload can undo what
newer messages did (`laterMessagesApplied` warns of this), and an expired one that still lacks its flight expires again at once.

The data exchange checks the inbox of every Scanner tenant once a minute. It has no HTTP endpoint: a degraded result is a log
warning and the metric `aero.inbox.degraded`; `aero.inbox.messages`, `aero.inbox.oldest.age` and `aero.inbox.handled` go with
it. Degraded means: a pending message older than 5 minutes, one waiting more than 24 hours for its flight, more than 1000
waiting, one dead or expired within the last 24 hours, or an inbox that cannot be read (`Inbox:Health`).

A BRS flight date is the date at the station, in the tenant setting `SCANNER.TimeZone`, else `FLIGHT.TimeZone`, else UTC with a
warning. Set it before `Aero.Scanner.Migrations` runs: it gives old flights their date once and does not redo it. Events of the
parser find departures by that date; an arrival can be from one day before the departure date at its origin to two days after.

The BRS keeps flight numbers without the airline code and without leading zeros, at least three digits, keeping an operational
suffix ("TK 100" and "TK0100" are both `100`, "TK 7" is `007`), and reads the numbers of messages the same way.
`Aero.Scanner.Migrations` corrects stored numbers; a number with an airline code that may have been cut to five characters stays
until the flight system sends the flight again.

Bag tracking: `ops.BagTrackingEvents` is the history of what happened to a bag, `ops.TrackingPoints` (with location code
aliases, `/api/tracking/points`, changes by administrators) the places. `Aero.Scanner.Migrations` copies
`ops.DepartureBagEvents` and `ops.ArrivalBagEvents` into the events on every start, only the rows not copied yet, with the
tenant's home airport as the station. Handheld operations and BSM / BUM messages now write the events themselves and the
old tables are no longer written. When this version is first deployed, stop `scanner-api` and the data exchange, run the
migrator, then start them: that run copies what the earlier version wrote last. The old tables are not changed.

The load, force load and unload requests of a handheld may carry a `ScanId`. `scanner-api` records it in the same inbox
(`Source` `device:{id}`) in the transaction of the action, so a repeated request answers with the bag as it is now and changes
nothing. A refused or failed request records nothing. The record is kept as long as other processed inbox rows (30 days).

Client apps are rows in the tenant catalog's `ClientApps` table. `Secret` holds a PBKDF2 hash, checked like a
password, and a row is valid only between `BeginDateTime` and `EndDateTime`. The tenant migrations create only
`Aero.Fids` (FIDS calling the Flight API), from the AppHost parameter `fids-client-secret`. For an external system,
generate a secret, share it, and insert the row with the hash this prints:

```powershell
$secret = '<the generated secret>'
$salt = [Security.Cryptography.RandomNumberGenerator]::GetBytes(16)
$hash = [Security.Cryptography.Rfc2898DeriveBytes]::Pbkdf2($secret, $salt, 100000, 'SHA256', 32)
"$([Convert]::ToBase64String($salt)).$([Convert]::ToBase64String($hash))"
```

`TextMessageParser.http` reads the secret of `Aero.TextMessageParser.Client` from the environment variable
`AERO_PARSER_CLIENT_SECRET`; set it before starting the editor. Do not write secrets into `.http` files.

The AppHost reads these parameters from its user secrets: `postgres-password`, `rabbitmq-password`,
`seed-admin-password`, `seed-normal-password`, `seed-readonly-password`, `tenancy-encryption-key`
(base64, 32 bytes), `fids-jwt-key`, `flight-jwt-key`, `textparser-jwt-key` and `fids-client-secret`. The JWT keys must be at
least 32 bytes long.

## Database migrations

```
dotnet tool restore
dotnet ef migrations add <Name> --project src/Flight/Aero.Flight.Migrations --context AeroFlightDbContext
```

Each `*.Migrations` project owns the migrations for its own context.

## Tests

The tests use xunit.v3 on the Microsoft Testing Platform (global.json selects it), so `dotnet test` takes `--project`.

```
dotnet test --project tests/Aero.Architecture.Tests
dotnet test --project tests/Aero.Flight.Tests
dotnet test --project tests/Aero.Fids.Tests
dotnet test --project tests/Aero.Scanner.Tests
dotnet test --project tests/Aero.Gateway.Tests
dotnet test --project tests/Aero.TextMessageParser.Api.Tests
dotnet test --project tests/Aero.Shared.Messaging.Tests
```

## Known issues

- Scanner is multi tenant: each tenant has its own `<tenantId>_scanner` database, found through the tenant catalog. It uses the Shared identity model (users, roles, permissions, tokens) plus a Scanner-owned
  `ScannerUserProfile` for the company link. Schemas are created by `Aero.Scanner.Migrations`, which must run
  before `Scanner.Api`; the AppHost does this.
- `Aero.Scanner.Mobile` (MAUI) is not built by CI.
- Open review findings are listed in `docs/review/REVIEW-REPORT.md`.
