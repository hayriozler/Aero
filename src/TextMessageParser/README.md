# TextMessageParser

Parses incoming baggage text messages (BSM, BSM CHG, BSM DEL, BPM, BUM, BCM FOM, BCM FCM) and stores the result.
A background service reads queued messages per tenant, parses them and applies them to the bag tables (see "Storage model").
Nothing is stored per parsed message: a re-sent message is counted, not parsed again, and the bag rows hold the current state.

## Projects

| Project | Role |
|---|---|
| `Aero.TextMessageParser.Domain` | `TextMessage`, element classes (`Elements/`), element validators (`Elements/Validators/`), `Consts`, `ErrorCodes` |
| `Aero.TextMessageParser.Application` | Message parsers (`Parsers/Messages/`), DTOs, `MessageProcessingService`, `MessageProcessor<T>`, publishing of the parsed events (`Publishing/`) |
| `Aero.TextMessageParser.Infrastructure` | EF context, claim SQL (`TextMessageParserDbContext.ClaimPendingAsync`) |
| `Aero.TextMessageParser.Api` / `Contracts` | HTTP endpoints and response types |

## How a message is processed

`MessageProcessingService` -> `MessageProcessor<TResult>.ProcessAsync` -> `MessageParserExtensions.ProcessMessage` -> `MessageParser<T>.Parse`.

The processor is picked by the message routing key: `Identifier + SecondaryIdentifier + ChangeOfStatus`
(`BSM`, `BSMCHG`, `BSMDEL`, `BUM`, `BCMFOM`, `BCMFCM`). Registration is in `Application/DependencyInjection.cs`
(`AddSingleton<...Parser>`, the handler dictionary and `InstallProcessors`).

`Parse` does the following, in order:

1. **Split into lines** (`ParserExtensions.SplitSpanMessage`). The header line, the secondary / change-of-status line
   (`FOM`, `CHG`, `DEL`) and the footer are skipped. Every other line is an element. Its identifier is the first 3
   characters (`.V/`, `.F/`, `.N/`, `.S/`, `.P/` ...) and its fields are the line split on `/`.
   `ParsedText[0]` is the identifier without the slash, so the first real field is `ParsedText[1]`.
2. **Validate the structure** (`MessageParser.ValidateMessage`):
   - the last line must be `END` + the message identifier (`ENDBSM`, `ENDBCM`), else `MessageEndInvalid`
   - the message must not be empty
   - every element identifier must be in the parser's element table, else `UNKNOWN_ELEMENT_FOUND`
   - mandatory elements must be present, else `MessageMissingMandatory`
   - elements that are not `IsMultiple` must not repeat, else `MessageDuplicate`
3. **Parse each element** (`MessageParser.ParseElements`). Each line goes to its `Element` class, which runs its
   validator first. A failed essential element (`Consts.EssentialElements`: V, F, I, O, N, P, S, W) fails the message.
   A failed non-essential element only adds a warning (stored in `ElementErrors`).
4. **Cross-element rules** (`ValidateResults`). BSM, BSM CHG and BSM DEL require a destination on the `.F/` element
   (`FlightRules.RequireOutboundDestination`).
5. **Map to a DTO** (`Handle`). BSM family: `BsmMapper` + `BsmFields.Read`. BCM: `BcmParserBase.Handle`.
6. **Store.** `MessageProcessor` hands the result to `ParsedBaggageWriter` (bags, passengers, events); errors go to `MessageErrors` / `ElementErrors`.

The element tables and the DTO per message type:

| Message | Parser | Header lines | Element table | Result |
|---|---|---|---|---|
| BSM | `BsmParser` | `BSM` | `BsmParserBase` (V mandatory, N mandatory, rest optional/conditional) | `DepartureBagDto` |
| BPM | `BpmParser` | `BPM` | same as BSM | `DepartureBagDto` |
| BSM CHG | `BsmChgParser` | `BSM`, `CHG` | same as BSM | `DepartureBagDto` |
| BSM DEL | `BsmDelParser` | `BSM`, `DEL` | same as BSM | `BagRemovalDto` |
| BUM | `BumParser` | `BUM` | its own table | `BagRemovalDto` |
| BCM FOM / FCM | `BcmFomParser`, `BcmFcmParser` | `BCM`, `FOM` / `FCM` | `BcmParserBase` (V, F mandatory; H, R optional) | `BcmDto` |

## Walkthrough: a BSM

```
BSM
.V/1LLHR
.F/BA123/10DEC/LAX/Y
.N/0125123456002
.P/SMITH/JOHN
.S/Y/12A/C/001
ENDBSM
```

| Line | Element class | What is read |
|---|---|---|
| `.V/1LLHR` | `BaggageSourceElement` | data dictionary version `1`, source indicator `L` (valid: L, T, X, R), airport `LHR`. No ack request. |
| `.F/BA123/10DEC/LAX/Y` | `OutboundFlightElement` | `BA123`: the 3rd character is a digit, so the airline is 2 characters: airline `BA`, flight `123`. Date `10DEC`, destination `LAX`, class `Y`. |
| `.N/0125123456002` | `BagTagElement` | 13 digits: prefix `0125`, first serial `123456`, `002` consecutive tags. `BsmFields.AddBagTags` expands this into two tags: `0125123456` and `0125123457` (serial modulo 1,000,000). |
| `.P/SMITH/JOHN` | `PassengerNameElement` | surname `SMITH`, given name `JOHN`. `BsmFields` builds the name as `JOHN SMITH`. |
| `.S/Y/12A/C/001` | `PassengerStatusElement` | authority to load `Y`, seat `12A`, passenger status `C` (valid: B, C, N, S), sequence `001`. The remaining fields are absent. |
| `ENDBSM` | footer | matches `END` + `BSM`, so the structure check passes |

Result (`DepartureBagDto`):

| Field | Value |
|---|---|
| AckRequest | null |
| AuthorityToLoad / AuthorityToTransport | true / false |
| SourceIndicator / SourceAirport | `L` / `LHR` |
| Airline / Flight number / Flight date / Destination | `BA` / `123` / `10DEC` / `LAX` |
| BagTagStatus | false (the status field is absent, `A` would make it true) |
| BagTags | `0125123456`, `0125123457` |
| Onward flights | none |
| PassengerStatus / PassengerName | `C` / `JOHN SMITH` |
| SecurityNumber / SequenceNumber | empty / `001` |
| PassengerClass | `Y` (from the `.F/` line) |
| SeatNumber | `12A` |
| BaggageWeight / ProfileStatus | null / null |

### BSM DEL

```
BSM
DEL
.V/1LLHR
.F/BA123/10DEC/LAX
.N/0125123456001
ENDBSM
```

The `DEL` line is the change-of-status line and is skipped like the header. The routing key is `BSMDEL`.
`BsmDelParser` reads the same elements but maps only what a removal needs. Result (`BagRemovalDto`): source
`L` / `LHR`, flight `BA` `123` `10DEC` to `LAX`, bag tags `0125123456`.
BSM CHG uses the same layout with a `CHG` line and produces a `DepartureBagDto` like a plain BSM.

### BCM FOM

```
BCM
FOM
.V/1LLHR
.F/BA123/10DEC
ENDBCM
```

`FOM` on the second line is the secondary identifier (routing key `BCMFOM`). The footer is `END` + the primary
identifier only, so it is `ENDBCM`, not `ENDBCMFOM`. Only `.V/` and `.F/` are mandatory, and the destination on
`.F/` is optional here. Result (`BcmDto`): sub type `Fom`, source `L` / `LHR`, flight `BA` `123` `10DEC`.

### How it fails

| Change to the BSM above | Outcome |
|---|---|
| Last line is `ENDBCM` | message error `MessageEndInvalid`, nothing parsed |
| An unknown line such as `.Z/ABC` | message error `UNKNOWN_ELEMENT_FOUND` |
| `.N/` line removed | message error, `.N/` is mandatory |
| `.N/0125123456000` | element error, at least 001 consecutive tags required |
| `.F/BA123/10DEC` (no destination) | element error `OUTBOUND_FLIGHT_NOT_CORRECT`, a destination is required for BSM |
| `.S/X/12A/C/001` | element error, authority to load must be Y or N (`.S/` is essential, so the message fails) |

The walkthrough was derived by reading the parser, element and validator code. It has not been run through the
service or covered by a test.

## Queue processing rules

Order matters: BSM, BSM CHG and BSM DEL for the same bag must be handled in the order they arrived.

- **Strictly sequential.** `MessageProcessingService.ProcessBatchAsync` handles one message at a time, with no
  parallelism within or across tenants. `MessageProcessingOptions.MaxParallelism` is no longer used.
- **Arrival order.** The claim (`ClaimPendingAsync`) picks up to `BatchSize` messages `ORDER BY ReceivedAtUtc` and marks
  them `PROCESSING` (`FOR UPDATE SKIP LOCKED`). `UPDATE ... RETURNING` does not guarantee row order, so the claimed IDs
  are re-read ordered by `ReceivedAtUtc, Id` before processing.
- **Transient failure.** If a message fails with a transient error (`FailureClassifier.IsTransient`: timeout, IO, HTTP, DB)
  and has attempts left (`MaxAttempts`), it goes back to `NOT_PROCESSED`. The batch stops there and the rest of the
  claimed messages are returned to the queue untouched (their `AttemptCount` is decremented). The failed message is the
  oldest, so the next claim picks it up first. The service then waits `PollInterval` before trying again.
- **Permanent failure.** A non-transient error, or a message out of attempts, is marked `ERROR` and the batch continues.
  A later message can therefore be processed without the failed one.
- **Shutdown.** On cancellation, the message in progress and the not yet started ones are returned to the queue
  immediately (short independent 5 second timeout). If that fails, stale recovery requeues them.
- **Stale recovery.** Messages stuck in `PROCESSING` longer than `StaleThreshold` (2 minutes) are requeued, or marked
  `ERROR` when they used all attempts. It runs every `RecoveryInterval` per tenant.

Defaults are in `MessageProcessingOptions` (`BatchSize` 50, `MaxAttempts` 3, `PollInterval` 5 s).

### Limitation: one instance only

Ordering only holds with **one** running instance of the service. Two instances can claim different rows at the same
time and process them concurrently, so a later message can finish before an earlier one. This is not handled on purpose:
running more than one instance is not expected. If it ever becomes necessary, the planned fix is a per-database Postgres
advisory lock around the claim (see GitHub issue #1).

## Storage model

Schema `ops`. The old row per parsed message (`ParsedMessages`, `ParsedBagTags`, `ParsedOnwardFlights`) is gone; the
same message sent twice used to give two rows.

| Table | One row per | Notes |
|---|---|---|
| `TextMessages` | distinct text per duplicate window | Append-only raw log. `SenderKey` (client of the token), `MessageType` (routing key), `TextHash` (SHA-256 of the normalised body), `DuplicateCount`, `LastReceivedAt`, `ProcessingStatus`, `ConsumedAt`, `DedupSequence`. Unique index `UX_TextMessages_Dedup` on (`SenderKey`, `MessageType`, `TextHash`, `DedupSequence`). |
| `ParsedDepartureBaggages` | bag on a flight | Unique on `TagNumber` + `AirlineCode` + `FlightNumber` + `FlightDay` (+ `FlightDate`, see Flight date). `Status` ACTIVE / DELETED / UNLOADED, `LastTextMessageId`, order key (`LastMessageAtUtc`, `LastPartNumber`), BPM `ProcessingData` (jsonb, latest .J .U .B .Q). Children: `ParsedDepartureBaggageOnwards`. |
| `ParsedPassengers` | passenger | Key (unique): PNR `.L` + name + flight when the message has a `.L`, else name + flight. The name stays in the PNR key because one PNR holds several passengers. Bags point to it (`PassengerId`): one passenger, many bags. |
| `DepartureBaggageEvents` | message x bag | History: bag, message type, text message id, event time, part number, `Applied`, parsed detail (jsonb). Also the outbox of the departure events. |
| `ParsedDepartureFlights` | flight at an airport | Unique on `AirlineCode` + `FlightNumber` + `FlightDay` (+ `FlightDate`) + `Airport` (the `.V` station). `State` OPEN / CLOSED, `OpenedAtUtc`, `ClosedAtUtc`, `LastTextMessageId`, the same order key as bags. |
| `DepartureFlightEvents` | BCM | History of FOM, FCM and DBM: text message id (unique, one event per message), event time, part number, `Applied`, `IsConsumed`. Also the outbox of the flight events. |
| `ParsedArrivalBaggages` | inbound-only (terminating) bag | Unique on `TagNumber` + inbound `AirlineCode` + `FlightNumber` + `FlightDay` (+ `FlightDate`); the inbound flight, its origin (.I airport) and class are stored inline, `ArrivalAirport` is the `.V` airport. `Status` ACTIVE / DELETED, the same order key as departure bags, passenger link through `ParsedPassengers`. There are no arrival flight tables: FOM and FCM exist for departures only. |
| `ArrivalBaggageEvents` | message x arrival bag | History of BSM, BSM CHG, BSM DEL and BPM of terminating bags, unique per text message and tag, `Applied`, `IsConsumed`. Also the outbox of the arrival events. |

**Flight date.** A message gives a date without a year (`12NOV`). It is kept as text in `FlightDate`, and `FlightDay` (`date`) holds the
full date: of the year before, of and after the receipt, the one nearest to the receipt date in UTC (the later one on a tie), see
`FlightDateResolver`. It is null when there is no date to read (no flight, or a `29FEB` with no leap year among the three). Bags,
flights and passenger keys are told apart by `FlightDay`; the unique indexes also hold `FlightDate` and treat nulls as equal
(`NULLS NOT DISTINCT`, PostgreSQL 15 or later), so rows without a full date stay unique too. The published events carry
`flightDay` next to `flightDate`.

**Departure or arrival?** `BagMessageRouting` is the one place that decides. A bag message with an `.F` and/or `.O` element is on the departure/transfer side (`ParsedDepartureBaggages`; its `.I` is kept as inbound info in the event data). A message with `.I` and neither `.F` nor `.O` (terminating baggage) goes to `ParsedArrivalBaggages`. A message without a bag tag stays departure-side history; a BUM always has `.F`; a BPM on the arrival side only adds processing data and changes no status.

**Duplicates.** `TextMessageIntake` (called by `POST /api/textmessages`) looks for the newest row with the same sender, message type and
text hash. The text is a duplicate when that row was last received at most `DuplicateDetection:Window` ago (`d.hh:mm:ss`, default
7 days, one window for all message types). The default is meant to be longer than any retransmission or replay after an outage. The
flight date in a message is day and month only, so the same words can mean another flight a year later. Every resend restarts the
window. After it the text is a new message: a new row with `DedupSequence` one higher, parsed and applied again. An insert that
loses a race fails on the unique index and is then counted as a duplicate of the winner (`UPDATE ... DuplicateCount + 1`, one
statement, no lost counts). Within the window a duplicate answers `200` with `alreadyProcessed: true`, the id of the first copy and the `.V`
acknowledgement request (`ackRequest`); a new message answers `202`. Normalising: trim, LF only, runs of white space collapsed,
empty lines dropped; with a transport envelope only the lines from the message identifier to `END...` count. A failed (ERROR)
message that is sent again is a duplicate too.

**Applying a message** (`ParsedBaggageWriter`, inside the same `SaveChanges` transaction as the message status):

| Message | Effect on the bag (per tag; a tag that is not known yet is created) |
|---|---|
| BSM, BSM CHG | create or update flight, authorities, weight, onward flights, passenger; status ACTIVE. A value the message does not carry keeps its value. |
| BSM DEL | status DELETED (the row stays, as a tombstone) |
| BUM | status UNLOADED |
| BPM | per bag and flight (see BPM groups): create or update like a BSM, keep the status and the authorities, replace `ProcessingData` with the .J and the bag's own .U/.B/.Q; `.B` tags count as bags |
| BCM FOM, FCM | no bag; a DepartureBaggageEvent without tag as before, plus the flight state below |

**Order.** Each bag remembers the key (message time = `TextMessage.ReceivedAtUtc`, `.V` part number, text message id) of the last
message applied. A message with a smaller key is stored in `DepartureBaggageEvents` with `Applied = false` and does not change the bag, so
an older BSM cannot overwrite a newer BSM CHG or bring back a deleted bag. The unique indexes on bag and passenger are the final
guard: two writers creating the same bag at once leave one row, the loser fails with a `DbUpdateException` that
`FailureClassifier` treats as transient, and the message is retried (it then finds the row).

**BPM groups.** One BPM can speak about several flights and load units, so `BpmGroups` reads its elements in message order: `.F`
opens a flight, `.U` sets the load unit, `.N`/`.B` name the bags of a group, and what follows them (`.Q`, `.X`, `.S`, `.P`, ...)
belongs to that group until the next `.N`/`.B`. `.J` holds for the whole message. There is one event per message, bag and flight
(the unique index on both bag event tables), and one without a bag for a load unit that had none (a container move).
`RawMessageParser` parses a text the same way without storing anything.

**Event contract.** The bag events carry `eventTimeUtc`, `applied` and, for a BPM, `processing`: the .J values as sent and
`tag` (load unit, compartment, load sequence, status code, screening). A BPM is published also when it was not applied
(`applied: false`); no other out-of-order event is. `id` is the id of the event and `bagTags` holds its one tag (empty for
a BCM). Events stored before this version have no `processing.tag`. The types are in `Aero.TextMessageParser.Contracts`.

**Migrations.** `ParsedBaggageModel` adds the columns and tables and converts the old rows (the old tables stay);
`DropLegacyParsedMessages` checks that every old row has an event and every old bag tag a bag, then drops the old tables.
Legacy copies of the same text keep a `#<id>` suffix on `TextHash`; the first copy counts them in `DuplicateCount`.
`ParsedFlightDay` adds `FlightDay`, fills it for the existing rows from the text date and `CreatedAtUtc` with the same rule,
rewrites the passenger keys and rebuilds the three unique indexes. Stop the parser while it runs: rows the previous version
writes afterwards have no `FlightDay` and are not found by the new one.
`BpmFeed` widens the unique index of both bag event tables by the flight and puts unapplied BPM events into the two "unconsumed"
indexes. Unapplied BPM events that were stored before it and never consumed are published once.

## Publishing (outbox)

`ParsedEventDispatcher` publishes, per tenant with a parser database and the Scanner interface, the events that are not marked
`IsConsumed`: flight events, departure bag events, arrival bag events, each in id order, to the exchange
`aero.baggage.events` with publisher confirms and as mandatory. An event is marked only after the broker confirmed it, so a
restart of the parser or the broker loses nothing and can at most send an event again with the same message id. The first
failure ends the run of that tenant and it is tried again after a growing wait. Without the Scanner's queue the publish is
refused and the events stay. Settings: section `EventPublishing`; the broker is the connection string `rabbitmq`. Queues,
dead letters and their recovery are described in the root `README.md`.

`TextMessages.ProcessingStatus` is RECEIVED (stored), PARSED (processed without errors) or FAILED (errors, or processing
failed); it is set by the intake and by the processing service. DUPLICATE is what `POST /api/textmessages` answers for a resend
(`processingStatus`) and what legacy folded copies were backfilled with; a resend never changes the status of the stored first
copy. `ConsumedAt` is set once, when the broker has confirmed every event the message produced (departure bag, departure
flight, arrival bag events). It is written only while null, so later runs and resends never move or reset it. A message that
produced no events keeps it null.

## Flight state (BCM FOM, FCM, DBM)

`ParsedFlightWriter` runs inside the same `SaveChanges` as the bag writer. FOM sets the flight `OPEN`, FCM sets it `CLOSED`; the
row is created by the first of them. The order rule is the one of the bags: a FOM or FCM older than the last one applied is only
written to `DepartureFlightEvents` (`Applied = false`), so a late FOM cannot reopen a flight a newer FCM closed. A FOM on an open flight
(another text, same flight) adds an event and leaves the state, and its time, as they are. The same text sent twice within
the duplicate window never gets here (text de-duplication), and the unique index on the flight is the final guard against two writers creating it at once.
DBM (delete baggage) changes no flight state: it is history only, and creates no flight.

The BCM is also a departure bag event without a tag. Migration `ParsedFlightModel` only adds the two tables; BCMs received
before it are not converted.

## API and consumer

The API takes messages and nothing else: `POST /api/textmessages` (needs a client token) and
`POST /api/textparser-auth/client-token`. The consumer of the events is `Aero.Scanner.DataExchange`
(`BaggageMessageConsumers`), which receives them for every tenant that has the TEXTPARSER and SCANNER interfaces and writes
them to the BRS (Scanner) database through its inbox. How an application gets a client id and secret is below.

## Clients: client id and secret

Clients are not parser configuration. Each one is a row in the `ClientApps` table of the tenant catalog database
(`tenant`), read on every token request, so adding or changing one needs no restart. There is no admin screen or command
for it; use SQL.

An application needs two values: a `client_id` and a `secret`.

| Column | Content |
|---|---|
| `Name` | The `client_id`, up to 35 characters, case-sensitive |
| `TenantId` | The tenant (airport). It must exist, be active and have a text parser database |
| `Secret` | PBKDF2-SHA256 hash of the secret (100,000 iterations) as `base64(salt).base64(hash)`, never the secret itself |
| `BeginDateTime`, `EndDateTime` | Validity period; `EndDateTime` may be empty |

The key is (`Name`, `TenantId`): a client that serves two airports needs one row per airport.

The tenant migrations seed the built-in clients `Aero.Fids.Client`, `Aero.Scanner.Client` and
`Aero.TextMessageParser.Client` and set their secrets from configuration (for the last one
`ClientApps:TextMessageParser:Secret`, in development the AppHost parameter `textmessageparser-client-secret`). Give a
new application its own `client_id`.

### 1. Generate the secret and its hash

PowerShell 7:

```powershell
$secret = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$salt   = [Security.Cryptography.RandomNumberGenerator]::GetBytes(16)
$hash   = [Security.Cryptography.Rfc2898DeriveBytes]::Pbkdf2($secret, $salt, 100000, 'SHA256', 32)
"$([Convert]::ToBase64String($salt)).$([Convert]::ToBase64String($hash))"   # goes into the database
$secret                                                                    # goes to the application
```

Hand the secret to the application's owner over a safe channel. It cannot be read back from the database.

### 2. Insert the row

In development the AppHost's PostgreSQL listens on port 5050; `psql` asks for the password (AppHost parameter
`postgres-password`). Another environment has its own `tenant` database, so add the client there too.

```powershell
psql -h localhost -p 5050 -U postgres -d tenant
```

```sql
INSERT INTO "ClientApps" ("Name", "TenantId", "Secret", "BeginDateTime", "EndDateTime")
VALUES ('<client_id>', '<TENANT>', '<hash from step 1>', now(), NULL);
```

### 3. Get a token

The direct development address is `http://localhost:5112`. To go through the gateway, use the address the Aspire
dashboard shows for `api-gateway`.

```powershell
$base  = '<parser or gateway address>'
$body  = @{ clientId = '<client_id>'; clientSecret = '<secret>' } | ConvertTo-Json
$token = (Invoke-RestMethod -Method Post -Uri "$base/api/textparser-auth/client-token" `
            -Headers @{ 'X-Tenant-Id' = '<TENANT>' } -ContentType 'application/json' -Body $body).data.token
```

A wrong client id or secret, or a row outside its validity period, is answered with 401.

### 4. Submit a message

The tenant comes from the token, so `X-Tenant-Id` is not needed.

```powershell
$message = "BSM`n.V/1L<AIRPORT>`n.F/<flight>/<date>/<destination>/<class>`n.N/<13-digit tag number>`nENDBSM"
Invoke-RestMethod -Method Post -Uri "$base/api/textmessages" `
    -Headers @{ Authorization = "Bearer $token" } -ContentType 'application/json' `
    -Body (@{ message = $message } | ConvertTo-Json)
```

`<13-digit tag number>` is the 10-digit bag tag followed by the 3-digit number of consecutive tags. The answer is 202,
or 200 with `alreadyProcessed = true` for a resend (duplicates are detected per `client_id`). When the token expires
(`Jwt:ExpiryMinutes`), request a new one; there is no refresh token.

### Change or end a client

Set a new secret (run step 1 again and store the new hash), or end the validity:

```sql
UPDATE "ClientApps" SET "Secret" = '<new hash>' WHERE "Name" = '<client_id>' AND "TenantId" = '<TENANT>';
UPDATE "ClientApps" SET "EndDateTime" = now()   WHERE "Name" = '<client_id>' AND "TenantId" = '<TENANT>';
```

A token issued before the change stays valid until it expires.
