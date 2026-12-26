# Flight dataset messaging

Status: approved by the owner. Step 1 (contracts and the Flight side) is built on the branch `flight-dataset-messaging`, uncommitted; FIDS and the Scanner do not send requests yet.

## 1. Goal and why

FIDS and the Scanner (`Aero.Scanner.DataExchange`) call the Flight REST API today to load flights and, for FIDS, the reference lists. That needs a login with a client secret, an HTTP client, the gateway and the Flight API to be up at start-up.

The new way: a service sends a small request message over RabbitMQ and Flight answers with one compressed message. The REST calls of FIDS and the Scanner go away.

The target is small airports: about 10 to 20 flights a day, so a 3 day window has 30 to 60 flights per direction and a few tenants. The design is sized for that and has no extra machinery for busy airports.

## 2. Decisions

1. One compressed reply message per request. No chunking, no parts. (A later version can add parts without breaking anything, see 4.6 in the design notes.)
2. A window is at most 3 days (between start date and end date). Flight validates it.
3. One generic request for every dataset type: `flights` and `metadata`. Same envelope, same reply format, same errors.
4. A service requests data when it starts. FIDS also has a button for when someone sees missing flights (the existing "Reload flight data" button on Display clients, renamed "Request flight data").
5. Flight always answers. A bad request gets an error reply with codes and reasons, never silence.
6. The reply never overwrites newer live state in the consumer.
7. REST endpoints that only FIDS and the Scanner use are removed, in the last step. Anything Flight Web uses stays.
8. Live events (`aeroflight.events`, `aeroflight.metadata-events`) are not changed and are never used for these replies, so live updates are not delayed.

## 3. Who talks to whom

```
FIDS (fids-service)            RabbitMQ                              Flight API
Scanner DataExchange
        |                                                                |
        |  dataset.requested                                             |
        |--> aeroflight.dataset-requests --> aeroflight.dataset-request-queue --> DatasetRequestConsumer
        |                                                                |  validate, read database,
        |                                                                |  JSON, gzip
        |  <-- aeroflight.dataset-replies  (key: {service}.{requestId})  |
        |<-- aerofids.dataset-replies  /  aeroscanner.dataset-replies <--|
        |
        |  live changes keep using aeroflight.events and aeroflight.metadata-events
```

| Item | Name |
|---|---|
| Request exchange | `aeroflight.dataset-requests` (topic) |
| Request routing key | `dataset.requested` |
| Request queue (Flight API listens) | `aeroflight.dataset-request-queue` |
| Reply exchange | `aeroflight.dataset-replies` (topic) |
| Reply routing key | `{service}.{requestId}`, for example `fids.0b8d3c0e-6a71-4d34-9a43-3d2f6c7a5d11` |
| FIDS reply queue | `aerofids.dataset-replies`, bound with `fids.*` |
| Scanner reply queue | `aeroscanner.dataset-replies`, bound with `scanner.*` |
| Reply dead-letter queues | `aerofids.dataset-replies.dead` and `aeroscanner.dataset-replies.dead` (`{queue}.dead`), plain queues without arguments, declared together with their reply queue |

The tenant travels in the AMQP header `tenant`, as for the other Flight messages. The request does not use `aeroflight.commands`, because that exchange feeds the Flight inbox, which is polled every 2 seconds.

## 4. Message formats

JSON, camelCase, `schemaVersion` 1.

### 4.1 Request, flights

```json
{
  "schemaVersion": 1,
  "requestId": "0b8d3c0e-6a71-4d34-9a43-3d2f6c7a5d11",
  "tenant": "ltba",
  "dataset": "flights",
  "reply": { "service": "fids" },
  "requestedAt": "2026-12-26T08:00:00Z",
  "filters": {
    "startDate": "2026-12-25",
    "endDate": "2026-12-27",
    "direction": "A",
    "flightTypeCodes": ["J"],
    "statuses": [],
    "resources": []
  }
}
```

* `direction` is `A` or `D` (named `direction`, because "flight type" already means the code `J` in Flight). Ask twice for both.
* `statuses` empty = all statuses. Values are flight status codes of the tenant (AIR CNL COM DIV EST INV LND OFB ONB SKD).
* `resources` empty = all. Values `Gate`, `Belt`, `Counter`, `ParkPosition`. They choose which resource columns are filled in the rows.
* `flightTypeCodes` default `["J"]`.

### 4.2 Request, metadata

```json
{
  "schemaVersion": 1,
  "requestId": "5e0c1a52-93b4-4a8e-8d63-0f5b4c1f2a90",
  "tenant": "ltba",
  "dataset": "metadata",
  "reply": { "service": "fids" },
  "filters": {
    "names": ["airports", "airlines", "countries", "terminals", "gates", "counters", "arrivalbelts", "departurebelts", "parkpositions"],
    "since": null
  }
}
```

`names` are the route names of the REST metadata lists. Empty = every dataset Flight supports for messaging. `since` (optional) returns only rows created or changed after that time; deleted rows are not reported.

### 4.3 Message properties

| Message | Properties |
|---|---|
| Request | `content-type: application/json`, `message-id` = requestId, persistent, `expiration` 120000 ms, headers `tenant`, `x-request-id`, `x-reply-service` |
| Reply | `content-type: application/json`, `content-encoding: gzip` (success), `correlation-id` = requestId, `type` = `dataset.reply` or `dataset.error`, headers `tenant`, `x-dataset`, `x-uncompressed-bytes` |

The `x-` headers on the request let Flight answer even if the body cannot be read.

### 4.4 Reply, success (shown before compression)

```json
{
  "schemaVersion": 1,
  "requestId": "0b8d3c0e-6a71-4d34-9a43-3d2f6c7a5d11",
  "tenant": "ltba",
  "dataset": "flights",
  "status": "completed",
  "generatedAt": "2026-12-26T08:00:00.412Z",
  "tenantTimeZone": "Europe/Istanbul",
  "count": 1,
  "data": [
    {
      "arrivalId": 104211, "departureId": 104212, "flightCode": "TK2154/2155",
      "arrivalAirlineCode": "THY", "arrivalFlightNumber": "2154",
      "departureAirlineCode": "THY", "departureFlightNumber": "2155",
      "flightDate": "2026-12-26", "arrivalStatus": "SKD", "departureStatus": "SKD",
      "sta": "2026-12-26T09:10:00+03:00", "eta": null, "std": "2026-12-26T10:05:00+03:00", "etd": null,
      "registration": "TC-JFA", "originAirportCode": "ESB", "destinationAirportCode": "ESB",
      "arrivalGates": "A12", "departureGates": "A12", "arrivalTerminalCode": "T1", "departureTerminalCode": "T1",
      "arrivalBaggageBelts": "1", "departureCounters": "1-4", "arrivalParkPositions": "P3", "departureParkPositions": "P3",
      "arrivalAirlineIataCode": "TK", "departureAirlineIataCode": "TK",
      "previousAirportCode": "ESB", "nextAirportCode": "ESB",
      "arrivalCodeShares": [], "departureCodeShares": []
    }
  ]
}
```

For `flights`, `data` is a list of the same rows `GET /api/flights` returns today, so FIDS and the Scanner keep their row mapping. For `metadata`, `data` is an object with one list per requested name (`"airports": [...]`, `"airlines": [...]`), each item the same JSON as the REST list item, plus `counts` per name.

`status: "completed"` is the completed marker: this one message is the whole answer. `tenantTimeZone` replaces the time zone the login returned.

### 4.5 Reply, error

Small, not compressed.

```json
{
  "schemaVersion": 1,
  "requestId": "0b8d3c0e-6a71-4d34-9a43-3d2f6c7a5d11",
  "tenant": "ltba",
  "dataset": "flights",
  "status": "error",
  "error": {
    "code": "validation_failed",
    "message": "The request is not valid. See details.",
    "retryable": false,
    "retryAfterSeconds": null,
    "details": [
      { "field": "filters.endDate", "code": "range_too_long", "message": "endDate is 6 days after startDate; the maximum is 3." },
      { "field": "filters.statuses[1]", "code": "unknown_value", "message": "'XXX' is not a flight status code." }
    ]
  }
}
```

| Code | Meaning | Retry |
|---|---|---|
| `unsupported_schema` | `schemaVersion` is not 1 | no |
| `invalid_request` | not valid JSON or envelope fields missing | no |
| `validation_failed` | a filter rule is broken; `details` lists all of them | no |
| `tenant_not_found`, `tenant_inactive` | unknown or inactive tenant | no |
| `not_allowed` | service not allowed, or the tenant has no interface for it | no |
| `result_too_large` | reply would be too big: narrow the window or the filters | no |
| `unavailable` | database or other temporary failure | yes |
| `internal_error` | unexpected failure | yes |

Only a message with no usable headers and no readable body gets no reply; it goes to the dead letter queue and is logged.

## 5. Validation rules

Flight collects all violations and returns them together.

| Field | Rule |
|---|---|
| `schemaVersion` | 1 |
| `requestId` | a GUID |
| `tenant` | equals the `tenant` header; tenant exists and is active |
| `dataset` | `flights` or `metadata` |
| `reply.service` | `fids` or `scanner` (configured allow list); Scanner needs the FLIGHT interface for the tenant |
| `startDate`, `endDate` | required dates; end not before start; end minus start at most 3 days (`Dataset.MaxRangeDays`) |
| `direction` | `A` or `D` |
| `statuses` | each value is a status code of the tenant; at most 20; no duplicates |
| `flightTypeCodes` | each value is a known flight type code |
| `resources` | each value is `Gate`, `Belt`, `Counter` or `ParkPosition` |
| metadata `names` | each value is a supported dataset name; at most 20 |
| metadata `since` | a timestamp, not in the future |

Size guard: if a flights window has more than 1000 rows, or the compressed reply is above 1 MiB, or the JSON is above 8 MiB, Flight answers `result_too_large`. With 30 to 60 flights per direction a reply is about 30 to 60 KB of JSON and about 4 to 7 KB compressed, far below these limits and far below the RabbitMQ message size limit.

## 6. Behaviour

When requests are sent:

| Who | When |
|---|---|
| FIDS | when the service starts (per active tenant: flights A, flights D, metadata); when the first screen of a tenant needs a board; when someone presses "Request flight data" on Display clients |
| Scanner | when the data exchange service starts (per tenant with the FLIGHT interface); the existing retry every 30 seconds if a request failed. No periodic re-sync. No button in the first release |

What the consumer does with a reply:

1. Check the reply belongs to a request it is waiting for (correlation id). A late or unknown reply is ignored.
2. Inflate (gzip, with a size cap), read the JSON, check `status`.
3. Apply the rows with its existing merge logic and never overwrite newer state:
   * FIDS first load: a row is added only if the board has no entry for that flight (`ApplyIfAbsent`).
   * FIDS reload: live changes are tracked from before the request; flights a live update touched meanwhile are skipped; flights in the window that are missing from the answer are removed (`TrackLiveChanges` + `Merge`).
   * Scanner: rows are upserted by remote flight id as today.
   * FIDS reference data: a new set is built from the reply and swapped in as one step.
4. Live events always win over a reply.

Timeouts and retries: wait 30 seconds per request; on timeout or a retryable error the existing cooldown applies (FIDS 10 seconds for boards, 30 seconds for reference data; Scanner 30 seconds). A non-retryable error is shown and not repeated. A request waiting in the queue expires after 2 minutes, so a restart of Flight does not replay old requests.

What FIDS shows (Display clients page, same button and alerts as today):

| State | Screen |
|---|---|
| Waiting | button disabled, "Requesting..."; screens keep their flights and live updates |
| Success | green alert with the counts per direction (yellow if the reference data part failed) |
| Error reply | red alert with the code and the reasons from `details`; boards stay as they were |
| No reply in 30 s | red alert: no answer from Flight, live updates continue, try again |

## 7. Security and tenant isolation

* No client secret and no token between the services.
* The tenant comes from the message header and must equal the body. Flight reads only that tenant's database, and the reply carries the same tenant.
* The reply goes only to `{service}.{requestId}` for a service in the allow list; a requester cannot choose another exchange or key.
* Read only. The same data FIDS and the Scanner already get from the REST API.
* The consumer limits how far it inflates a reply.
* Replies are never logged with their content, only ids, counts and sizes.
* Later, optional: separate RabbitMQ users with rights only for the exchanges each service uses.

## 8. What is removed and the order of the steps

Work happens on the branch `flight-dataset-messaging`. Each step builds and tests alone. REST stays until the last step.

| Step | What | Rough size |
|---|---|---|
| 1 | Contracts, shared gzip helper, Flight request consumer and handler (nothing sends requests yet) | 2 to 3 days |
| 2 | FIDS dataset client and reply consumer behind a flag (REST still the default) | 1.5 to 2 days |
| 3 | Switch FIDS to messaging; delete FIDS login, HTTP client, secret, gateway wiring in AppHost | 0.5 to 1 day |
| 4 | Scanner dataset client; delete Scanner login, HTTP client, secret, gateway wiring | 1.5 to 2 days |
| 5 (last) | Remove `POST /api/auth/client-token` from the Flight API, the shared handler and the FIDS/Scanner roles, client app seeds and secrets, and the tests that cover them | 1 day |

REST endpoints, who uses them:

| Endpoint | FIDS | Scanner | Flight Web | Decision |
|---|---|---|---|---|
| `POST /api/auth/client-token` | yes | yes | no | removed in step 5 (the Text Message Parser keeps its own `POST /api/textparser-auth/client-token`) |
| `GET /api/flights` | yes | yes | yes | keep |
| `GET /api/metadata/{airports, airlines, countries, terminals, gates, counters, arrivalbelts, departurebelts, parkpositions}` | yes | no | yes | keep |

The tenant time zone has no endpoint of its own: it was part of the client-token response of the Flight API (removed) and now comes in every reply.

## 9. What each agent implements

Flight:
* Contracts and constants (`aeroflight.dataset-*`, `dataset.requested`), request and reply records, error codes.
* `DatasetRequestConsumer` on `aeroflight.dataset-request-queue`; tenant scope as the inbox consumer does it.
* Validator that returns all violations; flights provider that calls the existing flight list query (one page, up to 1000 rows) and applies the `resources` choice; metadata provider with one source per dataset name; reply builder (JSON, gzip, size guard, error replies).
* Small shared changes: `MessageOptions` (content encoding, correlation id, type) on the publisher, optional headers on `ConsumedMessage`, `DatasetGzip` helper. Existing callers stay unchanged.
* Tests: validator, both providers, reply builder, consumer with a fake bus.

FIDS:
* `IDatasetClient` (Application) and its message implementation (Web): declare reply queue first, register the pending request before publishing, 30 second wait.
* Reply consumer on `aerofids.dataset-replies` that inflates, checks `status` and completes the request.
* `FlightBoardBootstrapper` and `ReferenceDataStore` use the client instead of HTTP; row mapping and merge stay as they are.
* Rename the Display clients button to "Request flight data"; keep the existing busy, success and error alerts; show error codes and reasons.
* Delete the login, HTTP client, secret and gateway wiring in the switch step.
* Tests: client (timeout, correlation, late reply, error mapping), merge with live updates, bootstrapper and reference store with a fake client.

Scanner:
* Same client and reply consumer pattern with queue `aeroscanner.dataset-replies`; mirror constants and records privately (no reference to Flight projects).
* `AeroFlightLoader` asks for flights through the client and keeps its row mapping (IATA codes, belts, park positions, previous and next airport are all in the rows).
* The window is at most 3 days (owner decision), one request per direction. The Scanner keeps listening to the live flight events on `aeroflight.events` as today; the dataset request is only the start-up load.
* Delete the login, HTTP client and secret in its own step.
* Tests: loader mapping, one request per direction, error handling.

## 10. Open questions and the chosen answers

The owner answered 1, 2 and the Scanner part of 5. For the others the builder chose a default, marked "default chosen, owner may change". (The coordinator's note mentions 12 questions in "section 17"; this document has 11 questions, in this section.)

| # | Question | Answer |
|---|---|---|
| 1 | `direction` (A or D) as the field name instead of `flightType`? | Yes (owner). |
| 2 | "Max 3 days": difference of the dates or 3 calendar days? | The difference: `endDate - startDate` at most 3, so 25 to 28 is allowed (owner). The Scanner uses the same maximum and sends one request per direction, no second request (owner). |
| 3 | `resources`: choose which columns are filled, or filter flights that have such a resource? | Choose which columns are filled; an empty list fills all. Default chosen, owner may change. |
| 4 | Default `flightTypeCodes` when omitted? | `["J"]`. Default chosen, owner may change. |
| 5 | Scanner: periodic re-sync and a button? | No periodic re-sync and no button in the first release (default chosen, owner may change). The Scanner keeps listening to the live flight events on `aeroflight.events`; the dataset request is only the start-up load (owner). |
| 6 | Metadata `since`: deleted rows are not reported. Acceptable? | `since` is left out of the first release: the field exists in the request, and a request that sets it gets `validation_failed` with the detail `not_supported`. Default chosen, owner may change. |
| 7 | One instance of FIDS and of the Scanner data exchange? | Yes, one of each. The Flight request consumer itself is safe with more instances of Flight. Default chosen, owner may change. |
| 8 | Roles `FidsService` and `ScannerService` and the `Aero.Fids` / `Aero.Scanner` client app rows? | Leave the data and stop seeding, in step 5. Done: no seed creates them any more; existing rows stay (the `ClientApp` table and its migrations are unchanged). |
| 9 | Timeouts: request expires in 2 minutes, wait 30 seconds, reply TTL 5 minutes? | Yes, as proposed (`DatasetLimits.RequestTtl`, `ReplyTtl`). Default chosen, owner may change. |
| 10 | Does anything else log in with a client token? | Yes: the Text Message Parser API issues its own client tokens at `POST /api/textparser-auth/client-token` (same `ClientApp` table, `IClientAppManager`, `ClientTokenCommand`, validator and `textmessageparser-client-secret`). That part stays. Only the Flight endpoint, its shared handler, the role map and the Fids/Scanner seeds and secrets were removed. |
| 11 | Keep the daily reference data refresh in FIDS? | No: reference data is loaded at start-up and by the button; live metadata events keep it current. Default chosen, owner may change. |

## 11. Step 1 as built

* Contracts (`Aero.Flight.Contracts`): `Topology` constants (exchanges, queues, `dataset.requested`, headers, `ReplyKey`) and `Datasets/` (`DatasetRequest`, `DatasetFilters`, `DatasetReply<TData>`, `DatasetError`, `DatasetErrorDetail`, names, error codes, limits, `DatasetGzip`, `DatasetJson`).
* Flight consumer: `DatasetRequestConsumerService` on `aeroflight.dataset-request-queue`; the work is in `DatasetRequestProcessor` (Application): parse, validate, tenant check, flights through `GetFlightsQueryHandler`, metadata through the metadata list handlers, gzip, size guard, error replies.
* Flight declares the request exchange and queue and the reply exchange. The reply queues (`aerofids.dataset-replies`, `aeroscanner.dataset-replies`) are declared by their service before it sends a request; a reply with no queue bound is dropped by the broker.
* Reply TTL 5 minutes is set per message; request TTL 2 minutes is set by the requester (`expiration`).
* Allowed services: `Dataset:AllowedServices` in the Flight configuration, default `fids` and `scanner`. A request without a usable GUID id or without an allowed service gets no reply and is dead-lettered.

## 12. Step 5 as built

* Removed: `POST /api/{tenant}/auth/client-token` of the Flight API and its handler registration, `ClientTokenCommandHandler` and `ClientAppRoles` (Shared.Application), the `Aero.Fids.Client` and `Aero.Scanner.Client` seeds and ids, the AppHost parameters `fids-client-secret` and `scanner-client-secret` with their `ClientApps__Fids__Secret`, `ClientApps__Scanner__Secret` and `FlightApi__ClientSecret` settings, the seeding of the `FidsService` and `ScannerService` roles, and the tests that covered them.
* Kept: `ClientTokenCommand`, `ClientTokenResponse`, its validator, `MapClientTokenEndpoint`, `IClientAppManager` and `ClientAppSeeder`, because the Text Message Parser API still issues client tokens (`ClientApps__TextMessageParser__Secret`, AppHost parameter `textmessageparser-client-secret`). The `ClientApp` table and all migrations are unchanged.
* Existing databases keep the `Aero.Fids.Client` / `Aero.Scanner.Client` rows and the two roles. They are harmless and unused; delete them by hand when wanted.
