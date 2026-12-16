# FIDS screen design kit

A screen design is a small web site: an `index.html` with the CSS, JavaScript, images and fonts it needs.
A display screen opens it, and the FIDS SDK sends it the flights to show and every change to them.

This kit holds a design (the files next to this README), plus what you need to work on it away from the server.

| In the kit | What it is |
|---|---|
| `index.html` and the other design files | The design. Change them as you like. |
| `sample-data/*.json` | Sample data for each screen type, for working without the server. `texts-<lang>.json` holds the screen texts of a language. |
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
Add `&lang=tr` or `&lang=ar` to see the screen in that language (`sample-data/texts-<lang>.json`).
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
// { tenant, name, screen, lang, rows, debug, logMessages, sample, preview }
```

### `FidsClient.connect(options)`

Connects to the hub and keeps the connection up. Reconnects by itself; after two minutes without a connection it
draws a red frame with "CONNECTION LOST" (in the screen's language) over the page.

```js
FidsClient.connect({
    tenant: p.tenant,
    name: p.name,
    screen: p.screen,            // position in a bank of screens, if any
    lang: p.lang,                // the language this screen asks for; without it, the lang of the address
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
It also reloads the page when an admin restarts the screen from the Display Clients page.

### `FidsClient.clock(info)`

The airport's wall clock. A screen PC can be set to any time zone, so never use its own; use this.

```js
var clock = FidsClient.clock(info);
clock.time();                                  // "14:05:09"
clock.date();                                  // "Saturday, 5 December 2026"
clock.format(new Date(), { weekday: 'short' }); // any Intl.DateTimeFormat options
```

`FidsClient.clock(info, 'nl-NL')` formats in another language. `FidsClient.locale(info)` is the locale of the screen's
language (Gregorian calendar, the digits of the flight times), so `FidsClient.clock(info, FidsClient.locale(info)).date()`
writes the date in it. The time zone stays the airport's.

### `FidsClient.bankSlice(items, info, bankSlot, rowsPerScreen)`

For flight lists shown on a bank of several screens side by side: one long list, screen 2 starting where screen 1
ends. Returns `{ items, slot, position, size, label }`: the items for this screen, and a label such as
"Screen 2 of 3", in the screen's language. When a screen of the bank is off, the next one takes over its part, so the first flights stay
visible. A single screen gets the first `rowsPerScreen` items.

### `FidsClient.routeAirports(item)`, `routeAirportAt(item, step)`, `routeRotation(info, onStep)`

A flight can have more than one route airport: the origin and the airport before it (arrival), or the airport after it and the
final destination (departure). The screen shows them one after another instead of only one.

```js
FidsClient.routeAirports(flight);          // [{ code, name, countryName }, ...] in the order the flight passes them; always at least one
FidsClient.routeAirportAt(flight, step);   // the airport of a step (0, 1, 2 ...), wrapping around; a one-airport flight always gives its airport
var stop = FidsClient.routeRotation(info, function (step) {
    // every info.routeRotationSeconds (3 by default, never under 2): put routeAirportAt(flight, step) on the screen
});
```

`routeRotation` is a timer on the screen; the server sends nothing for it. Start it again after a new `displayInfo` and call
the function it returned to stop the old one. Every flight uses the same step, so they all change together. Change the text
where it stands and give the place a fixed height and `white-space: nowrap`, so that the row does not move when a longer name
comes. A design that ignores all this keeps working: `routeAirportCode`, `routeAirportName` and `routeCountryName` are still
there and tell the final destination of a departure and the origin of an arrival, as before.

### `FidsClient.designators(item)`, `designatorAt(item, step)`

A flight with code shares is sold under several flight numbers: the operating one and the code shares. The screen shows them one
after another, with the airline name and logo of the number on the screen.

```js
FidsClient.designators(flight);          // [{ airlineCode, flightNumber, airlineName }, ...], the operating one first; always at least one
FidsClient.designatorAt(flight, step);   // the designator of a step, wrapping around
```

Use the step of `routeRotation`, the same for every flight and for route airports and flight numbers, so that everything changes
together. `airlineName` is missing when the airline is not in the reference data; show the code then. Take the logo from
`airlineCode` of the same designator, keep a fixed space for it (an airline may have none) and give the number and name one line.
A design that ignores this keeps working: `designators` and `airlineName` mean what they did.

## Messages

| Callback | When | Data |
|---|---|---|
| `onDisplayInfo` | On connect, and again when the language or its wording changes | `displayInfo`, below |
| `onBankSlot` | Banks only, when a screen of the bank comes or goes, and after a language or wording change | `{ position, slot, live }` |
| `onUpdate` | On connect, after every change and after a language or wording change | The data set of the screen type, below |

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
| `texts` | Every word of the standard design, by key (`CANCELLED`, `DELAYED`, `TITLE_DEPARTURES`, `COL_FLIGHT`, `GATE_SIDE_1`, ...), in the language of the screen. A design may use these keys or bring its own wording. See Languages below. |
| `routeRotationSeconds` | How many seconds each airport of a flight with more than one route airport, and each flight number of a flight with code shares, stays on the screen (Settings, Rotation on screens; 3 by default, 2 to 60). A sample without it uses 3. |
| `language`, `rightToLeft` | The code of that language (`en`, `tr`, `ar`, or one the airport added) and whether it is written right to left. |

Fields without a value are left out of every message.

### Languages

The airport's languages and their wording are kept on the FIDS admin page **Languages**. A screen's language is the
`lang` of its address (`&lang=ar`), else its display client's language; it keeps that one. A screen with neither shows
the airport's default language or, when **language rotation** is on (Settings), each of the chosen languages in turn.

The SDK keeps the texts of every language: the server sends them when the screen connects and again when wording or
languages change, and at a rotation switch only says which language to show. Your design does not deal with any of that.
When what the screen shows changes (another language, or edited wording of the one on screen), the SDK calls
`onDisplayInfo` again with the new `language`, `rightToLeft` and `texts`, then `onBankSlot` and `onUpdate` with what it
already has, without reconnecting. So a design that redraws from those three callbacks needs nothing more, but
`onDisplayInfo` must be safe to call again (do not add a timer or listener in it each time). If the SDK is told to show a
language it has no texts for, it keeps the screen as it is and asks the server for them.

For your design to handle any language:

- Set the direction and language on the page: `document.documentElement.dir = info.rightToLeft ? 'rtl' : 'ltr'` and
  `document.documentElement.lang = info.language`. Flexbox, grid and tables then mirror by themselves; use
  `text-align: start`, `margin-inline-start` and the like instead of `left` and `right`.
- Wrap times, flight numbers and codes in `<bdi dir="ltr">` and names in `<bdi>`, or right-to-left text reorders them
  (`101-104` can show as `104-101`).
- The server sends the complete set of texts: a text a language has not translated is the English one. A note or footer
  (optional text) the airport left out is an empty string. Fill `{time}`, `{flight}`, `{place}`, `{name}` and the like
  with your values.
- Airport, city, country and airline names come from the flight data and are not translated.

## Data sets

Times are sent twice: `scheduledTime` / `estimatedTime` as ISO 8601 in UTC, and `scheduledTimeLocal` /
`estimatedTimeLocal` as `HH:mm` in the airport's time. Show the local ones.
`designators` holds the operating flight number first and its code shares after it:
`[{ "airlineCode": "KL", "flightNumber": "1001", "airlineName": "KLM" }, { "airlineCode": "DL", "flightNumber": "9431", "airlineName": "Delta Air Lines" }]`.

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
| `designators` | Operating flight number and code shares, each with its `airlineName`. Use `FidsClient.designatorAt(item, step)`. |
| `status` | Flight status. |
| `scheduledTime`, `scheduledTimeLocal` | Scheduled time. |
| `estimatedTime`, `estimatedTimeLocal` | Estimated time, when there is one. |
| `terminalCode` | Terminal. |
| `routeAirportCode`, `routeAirportName`, `routeCountryName` | Destination of a departure, origin of an arrival. |
| `routeAirports` | Only for a flight with more than one route airport: `[{ code, name, countryName }]` in the order the flight passes them (arrival: origin, then the airport before it; departure: the airport after it, then the final destination). Missing for a flight with one. Use `FidsClient.routeAirports(item)`, which gives the one airport too. |
| `airlineName` | Operating airline. |
| `resources` | `[{ kind, code, status }]`, `kind` one of `Counter`, `Gate`, `Belt`, `Spot`. |
| `remark` | What to say about the flight: `{ code, tone, time }`, or missing when there is nothing to say. See Remarks below. |

### One resource: `Counter`, `Gate`, `ArrivalBelt`, `DepartureBelt`, `Spot` with a `resourceCode`

One item per flight at that resource (`sample-data/counter.json`, `gate.json`, `belt.json`). The flight fields as
above (including `routeAirports`), without `terminalCode` and `resources`, plus the resource:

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
