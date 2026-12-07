# FIDS screen design kit

A screen design is a small web site: an `index.html` with the CSS, JavaScript, images and fonts it needs.
A display screen opens it, and the FIDS SDK sends it the flights to show and every change to them.

This kit holds a design (the files next to this README), plus what you need to work on it away from the server.

| In the kit | What it is |
|---|---|
| `index.html` and the other design files | The design. Change them as you like. |
| `sample-data/*.json` | Sample data for each screen type, for working without the server. |
| `sdk/v1/fids-client.js` | A copy of the FIDS SDK, so the page runs from your own computer. |
| `lib/signalr/signalr.min.js` | A copy of the SignalR library the SDK uses. |

Upload the folder as a zip on the FIDS admin page **Screen Designs**. `sdk/` and `lib/` are left out of the upload:
on a screen, the page always loads them from the server, so they are kept up to date for you.

## Work on a design on your own computer

1. Unzip the kit and start any static web server in its folder, for example `npx serve` or
   `python -m http.server 8080`. (Opening `index.html` as a file does not work: browsers block reading the sample data.)
2. Open `http://localhost:8080/index.html?sample=sample-data/departures.json`.
   Use another file from `sample-data` for another screen type, or add `&rows=10` to change the number of lines.
3. Edit, save, reload.

With `?sample=` the SDK does not connect: it reads the file and hands it to your page as if the server had sent it.
Copy a sample file and change it to try other situations (a long list, a cancelled flight, an empty board).
On the admin page, **Download live data** gives you the airport's real data for a screen type in the same format.

## Upload, preview, publish

- **New Design** creates a design from a zip, or as a copy of a base design. **Versions** adds the next version of it.
- Every upload is a new version. Screens keep showing the published version until you publish another one.
- **Preview** shows a version with live data, as a display client of your choice would show it.
- **Publish** switches every screen that uses the design to that version straight away. To roll back, publish an
  older version.
- A design is for one screen type. On **Display Clients**, give a client a design of its type, or set a design as the
  default for its type on **Screen Designs**. Clients without either show the standard design.
- The admin page can also edit the text files of a version (HTML, CSS, JavaScript, JSON, SVG) and save the result as
  a new version.

### Rules for the files

- The page a screen opens is `index.html` at the top of the zip (or of the one folder in it).
- Allowed: `.html .htm .css .js .mjs .json .txt .md .svg .png .jpg .jpeg .gif .webp .ico .woff .woff2 .ttf .otf`.
- File and folder names: letters, digits, `.`, `-` and `_`. At most 200 files, 5 MB a file, 20 MB in all.
- Link your own files relatively (`css/board.css`, not `/css/board.css`).
- Load the SDK and SignalR from the server, exactly like this, before your own script:

  ```html
  <script src="/lib/signalr/signalr.min.js"></script>
  <script src="/sdk/v1/fids-client.js"></script>
  ```

- The page runs in a sandbox, with an origin of its own: no cookies, no `localStorage`, no pop-ups or forms.
  It can load files of its own and from the server, and connect to the FIDS hub through the SDK.

## The SDK

`/sdk/v1/fids-client.js` defines `window.FidsClient`. Version 1 keeps its API: your design does not break when the
server is updated.

### `FidsClient.params()`

What the screen's URL says. A display PC opens `/screen/?tenant=<tenant>&name=<display client>`, plus
`&screen=<n>` on each screen of a bank, and the server sends it on to its design with the same query.

```js
var p = FidsClient.params();
// { tenant, name, screen, rows, debug, logMessages, sample, preview }
```

### `FidsClient.connect(options)`

Connects to the hub and keeps the connection up. Reconnects by itself; after two minutes without a connection it
draws a red "CONNECTION LOST" frame over the page.

```js
FidsClient.connect({
    tenant: p.tenant,
    name: p.name,
    screen: p.screen,            // position in a bank of screens, if any
    debug: p.debug,              // log what the SDK does to the console
    logMessages: p.logMessages,  // log every message from the server
    onDisplayInfo: function (info) { /* what this screen is; first message */ },
    onBankSlot: function (slot) { /* banks only: which part of the list to show */ },
    onUpdate: function (items) { /* the whole data set, after every change */ },
    onStateChange: function (state) { /* 'connected', 'reconnecting', 'closed', 'failed' */ },
    onError: function (err) { /* e.g. no display client of that name */ }
});
```

`onUpdate` always gets the whole data set, sorted by `scheduledTime`, so a page can simply redraw everything.
When an admin publishes another version or changes the screen's design, the SDK reloads the page with the new one.

### `FidsClient.clock(info)`

The airport's wall clock. A screen PC can be set to any time zone, so never use its own; use this.

```js
var clock = FidsClient.clock(info);
clock.time();                                  // "14:05:09"
clock.date();                                  // "Saturday, 5 December 2026"
clock.format(new Date(), { weekday: 'short' }); // any Intl.DateTimeFormat options
```

`FidsClient.clock(info, 'nl-NL')` formats in another language.

### `FidsClient.bankSlice(items, info, bankSlot, rowsPerScreen)`

For flight lists shown on a bank of several screens side by side: one long list, screen 2 starting where screen 1
ends. Returns `{ items, slot, position, size, label }`: the items for this screen, and a label such as
"Screen 2 of 3". When a screen of the bank is off, the next one takes over its part, so the first flights stay
visible. A single screen gets the first `rowsPerScreen` items.

## Messages

| Callback | When | Data |
|---|---|---|
| `onDisplayInfo` | On connect | `displayInfo`, below |
| `onBankSlot` | Banks only, when a screen of the bank comes or goes | `{ position, slot, live }` |
| `onUpdate` | On connect and after every change | The data set of the screen type, below |

### `displayInfo`

| Field | |
|---|---|
| `name` | The display client's name. |
| `type` | The screen type: `DepartureFlightList`, `ArrivalFlightList`, `FullFlightList`, `Counter`, `Gate`, `ArrivalBelt`, `DepartureBelt`, `Spot`. |
| `resourceCode` | For a counter, gate, belt or park position screen: which one. Missing for an overview of all of them. |
| `location` | Free text from the display client. |
| `bankName`, `bankPosition`, `bankSize` | For a bank of screens: its name, this screen's position (1 = left), the number of screens. |
| `timeZone`, `utcOffsetMinutes` | The airport's time zone (IANA id) and its current offset. Use `FidsClient.clock(info)`. |
| `terminalCode`, `terminalName` | The terminal of the screen's resource, when known. |
| `remarkColors` | `{ ok, info, warn, alert, muted }`: the colour (`#rrggbb`) the airport chose for each remark tone in Settings. Apply them to the page, as the standard design does with CSS variables. |
| `texts` | Every word of the standard design, by key (`CANCELLED`, `DELAYED`, `TITLE_DEPARTURES`, `COL_FLIGHT`, `GATE_SIDE_1`, ...), in the language of the screen: the `lang` of its address (`&lang=tr`), else its display client's language, else the tenant's default language from Settings. The server always sends the complete set, with English for anything a language lacks; its source is `ScreenTexts`. `displayInfo.language` says which language it is. `{time}`, `{flight}` and `{place}` stand for values the screen fills in. An optional text (a note or footer) is an empty string when the airport hid it. A design may use these keys or bring its own wording. |

Fields without a value are left out of every message.

## Data sets

Times are sent twice: `scheduledTime` / `estimatedTime` as ISO 8601 in UTC, and `scheduledTimeLocal` /
`estimatedTimeLocal` as `HH:mm` in the airport's time. Show the local ones.
`designators` holds the flight number first and its code-shares after it: `[{ "airlineCode": "KL", "flightNumber": "1001" }, ...]`.

Flight `status`: `SCHEDULED`, `BOARDING`, `DEPARTED`, `LANDED`, `CANCELLED`, `DIVERTED`, `UNKNOWN`.
Resource status (gate, counter, belt): `OPEN`, `CLOSED`, `UNKNOWN`, or missing when not known.
Airline logos: `/images/airlines/<airline>/lg`, as the standard design uses with `airlineName`, for example
`<img src="/images/airlines/KLM/lg" onerror="this.remove()">`. Which logos and sizes exist depends on the airport's
logo folder, so hide the image when there is none.

### Flight lists: `DepartureFlightList`, `ArrivalFlightList`, `FullFlightList`

One item per flight (`sample-data/departures.json`, `arrivals.json`):

| Field | |
|---|---|
| `flightId` | Unique per flight. |
| `flightType` | `Departure` or `Arrival`. |
| `designators` | Flight number and code-shares. |
| `status` | Flight status. |
| `scheduledTime`, `scheduledTimeLocal` | Scheduled time. |
| `estimatedTime`, `estimatedTimeLocal` | Estimated time, when there is one. |
| `terminalCode` | Terminal. |
| `routeAirportCode`, `routeAirportName`, `routeCountryName` | Destination of a departure, origin of an arrival. |
| `airlineName` | Operating airline. |
| `resources` | `[{ kind, code, status }]`, `kind` one of `Counter`, `Gate`, `Belt`, `Spot`. |
| `remark` | What to say about the flight: `{ code, tone, time }`, or missing when there is nothing to say. See Remarks below. |

### One resource: `Counter`, `Gate`, `ArrivalBelt`, `DepartureBelt`, `Spot` with a `resourceCode`

One item per flight at that resource (`sample-data/counter.json`, `gate.json`, `belt.json`). The flight fields as
above, without `terminalCode` and `resources`, plus the resource:

| Screen type | Resource fields |
|---|---|
| `Counter` | `counterCode`, `counterStatus`, `counterDisplayCode` (the counters to show together, e.g. `11-12`) |
| `Gate` | `gateCode`, `gateStatus`, `remark` |
| `ArrivalBelt`, `DepartureBelt` | `beltCode`, `beltStatus`, `remark` |
| `Spot` | `spotCode`, `spotStatus` |

A flight that leaves the resource (its gate was changed, for example) is removed from the data set.

### All resources of a type: the same types without a `resourceCode`

One item per resource: `{ code, status, flights: [{ flightId, designators, status, scheduledTime,
scheduledTimeLocal, estimatedTime, estimatedTimeLocal }] }`.

### Remarks

Flight lists, gates and belts carry a `remark` the server worked out, so every design says the same thing and no design
needs its own status rules. It is `{ code, tone, time }`:

- `code` names the message: `CANCELLED`, `DIVERTED`, `DEPARTED`, `BOARDING`, `LANDED`, `DELAYED`, `EXPECTED`, `SCHEDULED`,
  `GO_TO_GATE`, `GATE_OPEN`, `CHECKIN_OPEN`, `BAGGAGE_ON_BELT`, `BELT_OPEN`, `BELT_CLOSED`. Look the wording up by it, in
  your own language and style.
- `tone` is the emphasis: `ok`, `info`, `warn`, `alert` or `muted`. Use it as a class name. Its colour comes from `displayInfo.remarkColors`.
- `time` is the local time that goes with `DELAYED`, `EXPECTED` and `LANDED` (`14:30`), when there is one.
