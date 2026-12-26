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
(`/api/textmessages` and `/api/textparser-auth` to `textmessageparser-api`), `/flight/**` to `flight-api` and
`/fids/**` to `fids-service`, with the prefix removed. Callers of `textmessageparser-api` first get a client token
from `POST /api/textparser-auth/client-token` (body `clientId` and `clientSecret` of one of the tenant's client apps,
header `X-Tenant-Id`), then send it as `Authorization: Bearer`; the token carries the tenant. Submitting messages is all
its API does. Its background processor works through every active tenant that has a text parser database.

Calls between components go through the gateway, not service to service. `flight-web`
calls the Flight API at `FlightApi:BaseAddress` (default `https+http://api-gateway`) with the path
prefix `FlightApi:PathPrefix` (default `/flight`), which `Aero.ServiceDefaults` adds to every request. In a deployment
set `FlightApi__BaseAddress` to the gateway's address, and point the gateway at the real backends with
`ReverseProxy__Clusters__flightCluster__Destinations__flight-api__Address` (and the same for the other clusters).
The `/flight` route has its own rate limit (`RateLimit:Internal:PermitLimit`, per minute and client address, because the
web hosts call for all their users), a 10 MB body limit and a 2 minute activity timeout.

`fids-service` does not call the Flight API over HTTP. At start-up and on the "Request flight data" button of Display clients it sends a dataset request over RabbitMQ (`aeroflight.dataset-requests`) and reads the gzip reply from `aerofids.dataset-replies`; see `docs/flight-dataset-messaging.md`. `scanner-data-exchange` does the same with `aeroscanner.dataset-replies`. Neither has a client secret: the Flight API has no client-token endpoint any more.

### Gateway shared secret

`flight-api`, `scanner-api` and `textmessageparser-api` accept only calls that came through the gateway. The gateway adds
the header `X-Aero-Gateway: <secret>` to every request it forwards (it removes any value the client sent first); an API
answers 403 with an empty body when the header is missing or wrong (constant-time comparison). Every path of these three
APIs is protected except `/health` and `/alive`, which stay open for container health checks inside the container network.
`fids-service` and `flight-web` serve pages, static files, SignalR/Blazor and screen calls that users and displays open
directly, so they check nothing.

- `Gateway__SharedSecret` is the secret (environment variable, never a file in the repository). Generate one with
  `openssl rand -hex 32`. The gateway and the three APIs need the same value.
- `Gateway__RequireHeader` switches the check. Default: on, except in the Development environment. With it on and no
  secret, a service refuses to start. The gateway sends the header whenever a secret is set.
- The AppHost creates a random secret on every start and gives it to the gateway and the APIs, so F5 needs no setup.
  Aspire still reaches the services without the header in Development because the check is off there; set
  `Gateway__RequireHeader=true` to test it.
- Rejected calls are logged at Warning (method and path only, at most one line per 30 seconds per service).

### Parsed events to the BRS

The parser publishes what it parsed (baggage and flight events) to RabbitMQ, and the BRS data exchange
(`scanner-data-exchange`) takes it into the inbox of the tenant's BRS database (`messaging.InboxMessages`). Both need the
connection string `rabbitmq` (the AppHost gives it); without it they log a warning and the events stay in the parser database.

- **Outbox.** The event tables of the parser are the outbox: an event is written in the same transaction as the parsed data
  and marked (`IsConsumed`, then `ConsumedAt` of the text message) only after the broker confirmed it. A broker or parser
  that is down or restarting delays events and loses none. Section `EventPublishing` of the parser: `PollInterval` (1 s),
  `MaxBackoff` (30 s, the longest wait of a failing tenant), `BatchSize` (100).
- **Routing per tenant.** Topic exchange `aero.baggage.events`, routing key `{tenant}.{message type}`, one durable queue
  `aeroscanner.baggage.{tenant}` with a single active consumer, and `aeroscanner.baggage.{tenant}.dead`. The data exchange
  declares them, for tenants with the TEXTPARSER and SCANNER interfaces, within a minute of a tenant getting both. Until
  a tenant's queue exists its publishes are refused and its events wait in the parser database; other tenants go on.
- **Order and repeats.** Events of a flight and date arrive in the order the parser stored them. A message can be delivered
  twice (a restart between the confirmation and the mark); it has the same message id and the inbox stores it once.
- **Failures.** While the BRS database or the tenant catalog cannot be reached the message stays in the queue and is tried
  again; it is not dead-lettered. Only a message that can never be stored goes to the dead-letter queue: unreadable, of
  another tenant, of an unknown type or version, or refused by the database as data. Nothing purges or alerts on that queue.
- **Getting a dead bag message back.** Look at it in the management UI (queue `aeroscanner.baggage.{tenant}.dead`; headers
  `x-error`, `x-original-routing-key`; the body holds passenger names). After fixing the cause, move it back to
  `aeroscanner.baggage.{tenant}` with its properties and headers unchanged, for example with the shovel plugin
  (`rabbitmq-plugins enable rabbitmq_shovel rabbitmq_shovel_management`, then "Move messages" on the dead queue). It is then
  behind the newer messages: a moved BSM, delete or unload can undo what they did.

The data exchange applies the inbox in order, per flight and date. An event whose flight or bag is missing waits for it and
expires 7 days after the flight date; one that fails 8 times is marked Dead. Settings are in the section `Inbox` (processed
and skipped messages are deleted after 30 days, expired after 30, dead after 90; the payloads hold passenger names). Run
`Aero.Scanner.Migrations` before starting `scanner-api` or the data exchange.

The RabbitMQ flight updates of Aero Flight go through the same inbox (`Source` `aodb`): an update is acknowledged once it
is stored, and one that fails is tried again before any later one of that tenant, until it is marked Dead. The order is kept with one
instance of the data exchange. The REST load at startup and `/api/flight-interface` apply flights directly.

The RabbitMQ consumers of Flight (commands), FIDS (flight and metadata changes) and the Scanner (flight updates) share one
base (`RabbitMqConsumer`). A tenant's messages are handled in order and tenants do not wait for each other. A failing message is
tried again after 1, 5 and 30 seconds and then moved to the queue `{queue}.dead`, as is one without a tenant or of an unknown one.
After 3 such messages of a tenant in a row, its further ones go there untried, with one trial every 30 seconds. Headers of a dead
message: `tenant`, `x-original-routing-key`, `x-error` (exception type only), `x-attempts`. To deliver one again, move it back to
its queue (for example with the shovel plugin of the management UI); nothing does that by itself, and the dead-letter queues are
not purged. The queues themselves are declared as before, so an existing broker needs no change.

Flight uses three topic exchanges (`Aero.Flight.Contracts/Topology`): `aeroflight.commands` for messages sent to Flight
(consumed from the queue `aeroflight.command-queue`), `aeroflight.events` for flight changes and
`aeroflight.metadata-events` for metadata changes.

They were called `aeroflight.inbound`, `aeroflight.flights` and `aeroflight.metadata`. An external system must publish to
`aeroflight.commands` instead of `aeroflight.inbound`, and one that subscribes must bind to the new event exchanges. Routing
keys, headers and payloads are unchanged. To upgrade an existing broker:

1. Stop the external publishers and the old Flight API. An old instance that keeps running writes outbox rows with the old
   names.
2. Run `Aero.Flight.Migrations`. It moves the outbox rows that are not published yet to the new names.
3. Start FIDS, the Scanner data exchange and any external subscriber **before** the new Flight API: a topic exchange drops
   what no queue is bound to.
4. Start the Flight API, move the commands left in the old queue (below), then point the publishers to the new exchange.

Nothing deletes the old objects. `aeroflight.inbound-messages` stays bound to `aeroflight.inbound`, so a publisher that was
not changed is still confirmed by the broker while its commands pile up there unread. That queue and its `.dead` queue
can hold messages. The FIDS and Scanner queues keep their names and their old bindings.
To move commands, use a dynamic shovel to the new **exchange**; "Move messages" in the management UI replaces the routing
key with the queue name, and the command then fails.

```
rabbitmq-plugins enable rabbitmq_shovel rabbitmq_shovel_management
rabbitmqctl set_parameter shovel drain-commands '{"src-protocol":"amqp091","src-uri":"amqp://","src-queue":"aeroflight.inbound-messages","dest-protocol":"amqp091","dest-uri":"amqp://","dest-exchange":"aeroflight.commands","src-delete-after":"queue-length"}'
```

The messages of `aeroflight.inbound-messages.dead` carry their routing key in a header, so they can be moved as they are to
`aeroflight.command-queue.dead`. Delete the old exchanges and queues by hand once they are empty.

Inbox operations (`scanner-api`, administrators, the inbox of the own tenant): `GET /api/inbox/summary` (count and oldest age
per status), `GET /api/inbox/messages?status=Dead` (also `source`, `type`, `afterId`, `limit`), and
`POST /api/inbox/messages/{id}/requeue` or `POST /api/inbox/requeue` with `{"ids":[...]}` for dead and expired messages.
A message that changes bags (BSM, BSM CHG, BSM DEL, BUM; not BPM) and a flight update are refused with 409 until the request confirms it
(`?confirm=true`, or `"confirm": true` in the body); a bulk call with one such message then requeues nothing. No
response carries a payload, and errors are kept as exception types without their message text. Handheld scan records are not
shown and cannot be requeued. A requeued message is applied as if it were new: an old BSM, delete or unload can undo what
newer messages did (`laterMessagesApplied` warns of this), and an expired one that still lacks its flight expires again at once.

The data exchange checks the inbox of every Scanner tenant once a minute. It has no HTTP endpoint: a degraded result is a log
warning and the metric `aero.inbox.degraded`; `aero.inbox.messages`, `aero.inbox.oldest.age` and `aero.inbox.handled` go with
it. Degraded means: a pending message older than 5 minutes, one waiting more than 24 hours for its flight, more than 1000
waiting, one dead or expired within the last 24 hours, or an inbox that cannot be read (`Inbox:Health`).

A Flight flight date is the day of STA / STD at the station (`FLIGHT.TimeZone`, else UTC). A flight number is used once per
direction and flight date, whatever the airline code; case and spaces do not count, cancelled flights do, estimated times do not.
A unique index enforces it. The migration `UniqueFlightPerDay` stops, changing nothing, while the database holds duplicates.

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

BPMs add one tracking event per message, bag and flight and change no bag status. The type is the first of: the `.B` code
(`NAL` NotLoaded, `OFF` Offloaded, `UNS` NotSeen; `OND` and `ONA` are Seen), the tracking point whose alias is the `.J`
read location, a `.U` with a compartment (LoadedOnAircraft) or without one (Containerised), else Seen. With the system
configuration `TRACK.CONTAINER_LOADS` = `true` a container scan counts as LoadedOnAircraft. On an arrival BPM a `.U`
is always Containerised, with or without a compartment and whatever the setting. The time is the `.J` date and
time (`L`: the station's time zone, `Z`: UTC), else when the parser received the message. A BPM for a bag the BRS does not
know is recorded and linked when the BSM arrives; one for a flight it does not have waits like other messages; one
without `.F` / `.I` is recorded against the tag alone and is not linked later. `.X` screening results are kept as the result
code; `.R` text is not stored.

`GET /api/tracking/bags/{tag}/journey?from&to&airline` lists the events of a tag in the order they happened, with the first
evidence of acceptance, load, transfer and arrival; no passenger data. Without `from` and `to` it covers the 30 days up to
the latest event. `GET /api/tracking/unmapped-locations` lists the read locations that no alias explains; adding the alias
also places the old events in journeys (their recorded type stays, `effectiveEventType` shows the new one). Both are for
administrators and ramp supervisors of a handling agent; a handling company sees the events of the flights it handles.

The load, force load and unload requests of a handheld may carry a `ScanId`. `scanner-api` records it in the same inbox
(`Source` `device:{id}`) in the transaction of the action, so a repeated request answers with the bag as it is now and changes
nothing. A refused or failed request records nothing. The record is kept as long as other processed inbox rows (30 days).

Client apps are rows in the tenant catalog's `ClientApps` table. `Secret` holds a PBKDF2 hash, checked like a
password, and a row is valid only between `BeginDateTime` and `EndDateTime`. Only the Text Message Parser API issues client tokens. The tenant migrations create one:
`Aero.TextMessageParser.Client`, from the AppHost parameter `textmessageparser-client-secret`. Older databases may still hold
the unused `Aero.Fids.Client` and `Aero.Scanner.Client` rows from when FIDS and the Scanner called the Flight API. To add one for another application (secret, hash, insert, token), follow
[Clients](src/TextMessageParser/README.md#clients-client-id-and-secret) in the parser README.

`TextMessageParser.http` reads the secret of `Aero.TextMessageParser.Client` from the environment variable
`AERO_PARSER_CLIENT_SECRET`; set it before starting the editor. Do not write secrets into `.http` files.

The AppHost reads these parameters from its user secrets: `postgres-password`, `rabbitmq-password`,
`seed-admin-password`, `seed-normal-password`, `seed-readonly-password`, `tenancy-encryption-key`
(base64, 32 bytes), `fids-jwt-key`, `flight-jwt-key`, `textmessageparser-jwt-key`, `scanner-jwt-key`,
and `textmessageparser-client-secret`. The JWT keys must be at least
32 bytes long.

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
