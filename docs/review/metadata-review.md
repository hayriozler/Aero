# Seed and metadata review: what identifies AYT / Turkey

Purpose: the repository is public and the app will be shared with friends. This review lists every seeded or sample
data set, what in it identifies one airport (AYT, Antalya) or Turkey, and what to replace it with.

Status: sections 1 to 8 are the review as first written (only the airline, aircraft type and aircraft seeds were changed then). Section 9 records the later switch of Flight and FIDS to the fictional airport.
Every other table below is untouched. The owner picks from the suggestions.

Counts are data rows (header not counted) of the CSV or of the seeder list, as of this change.

## Suggested fictional airport (used by the suggestions below)

| Item | Suggestion |
|------|------------|
| Tenant id / home airport code | `ZMA` ("Zeta Metro Airport"). It is not in `airports.csv`. The tenant id is also the home airport code (`FLIGHT.HomeAirport`), so `airports.csv` needs a row for it. |
| ICAO code | `ZZMA` is fictional; nothing in the code reads it |
| Time zone | `UTC` (in `timezones.csv`), or any zone that is not Europe/Istanbul. `Europe/Istanbul` is the clearest hint. |
| Terminals | `A` = Domestic, `B` = International (two letters, no `T1`/`T2`/`D`) |
| Gates | `A01`-`A06`, `B01`-`B14`; counters `1`-`60`; belts `A1`-`A4` arrival, `B1`-`B8` arrival, chutes for departure |
| Park positions | `P01`-`P40` plus a cargo apron; no real coordinates |
| Airlines on demo flights | the generic list from Job B (see below) |

---

## 1. Flight seeds (`src/Flight/Aero.Flight.Migrations/Seeds`)

| Table / file | Rows | What identifies AYT / Turkey | Suggested replacement | Recommendation |
|---|---|---|---|---|
| `airports.csv` | 5,172 | The whole world list is generic, but `AYT` (Antalya, LTAI) is the home airport and 61 rows have country `TR` (Turkish airports: ADA, ADB, AYT, BJV, DLM, ESB, GZP, IST, SAW ...). Only 1 row has a time zone. 55 rows are country type `D` (domestic = Turkey). | Add one fictional home airport `ZMA` (country type `D`). Keep the world list: it is public data. Optionally set the country type of the Turkish airports to `I` once `ZMA` is in another country. | Add `ZMA` row; keep the rest. |
| `countries.csv` | 208 | `TR` is named `TURKIYE` and is the only country with type `D` (domestic). So "domestic" means Turkey everywhere (FlightSeeder, country-type resolver, FIDS). | Make the fictional country the `D` one: add `ZZ` "Zetaland" as `D`, set `TR` to `I`. Needs `country_type_code` of the home airport to match. | Change together with `airports.csv`. |
| `country_types.csv` | 4 | None (D, T, I, A). | none | Keep. |
| `regions.csv` | 11 | None (IATA regions). | none | Keep. |
| `terminals.csv` | 3 | `D` Domestic Terminal, `T1`/`T2` International Terminal 1/2 are the AYT layout, and FlightSeeder, FIDS `DisplayClientSeeder` and the FIDS sample data use the same codes. | `A` Domestic, `B` International (add a third only if needed). | Replace; update FlightSeeder `_terminals`, `DisplayClientSeeder`. |
| `gates.csv` | 20 | Codes `04`-`07` (D), `08`-`15` (T1), `60`-`67` (T2); descriptions "T1 Bridge", "Domestic Bridge"; real capacities. | `A01`-`A06`, `B01`-`B14`, terminal and description generic. | Replace; FIDS screens `T1_Gate_08..12` follow the codes. |
| `gate_types.csv`, `gate_statuses.csv` | 3 / 7 | None. | none | Keep. |
| `counters.csv` | 173 | Terminal split (D 38, T1 60, T2 75) copied from AYT; Turkish descriptions `UZUN`/`KISA` (long/short), `CIP KONTUAR 1-6`, `1. ADA`..`5. ADA` ("island"), `OVERSIZE`. 32 rows have no description. | Counters `1`-`60` in two terminals, descriptions "Island 1", "Island 2", "VIP 1", "Oversize". | Replace; FIDS screens `T1_Counter_101..110` follow the codes. |
| `counter_statuses.csv` | 5 | None. | none | Keep. |
| `arrival_belts.csv` | 16 | `T1 1.Belt`, `T2 3.Belt`, `Domestic 2.Belt`, codes 101-106, 201-206, 301-304 (AYT numbering). | `A1`-`A4`, `B1`-`B8`. | Replace. |
| `departure_belts.csv` | 55 | 55 chutes numbered 101-124, 221-263 (AYT numbering), `Domestic Chute 1/2`. | `A1`-`A4`, `B1`-`B10`. | Replace. |
| `arrivalbelt_statuses.csv`, `departurebelt_statuses.csv` | 6 / 5 | None. | none | Keep. |
| `parkingpositions.csv` | 116 | Stand numbers follow the AYT apron (77 `P`, 39 `T`). No coordinates (all empty), so nothing leaks geographically. | `P01`-`P40`, `T01`-`T12`. | Replace (low risk, optional). |
| `parkposition_types.csv` | 5 | None. | none | Keep. |
| `flight_status.csv` | 10 | None. (The file was reduced to the 10 own codes AIR CNL COM DIV EST INV LND OFB ONB SKD; nothing identifying.) | none | Keep. |
| `flight_types.csv` | 19 | None (IATA service types). | none | Keep. |
| `deboarding_statuses.csv` | 5 | None. | none | Keep. |
| `delayreasons.csv` | 87 | None. IATA delay codes in English. | none | Keep. |
| `remarks.csv` | 27 | Row `RESA`: "RESA ya transfer olacak uçuşlar" (Turkish); `TRSFR` "Transfer to Intranet" (an AYT system). | Delete these two rows or translate. | Fix 2 rows. |
| `company_types.csv` | 4 | Typo "REPRESANTATIVE" (Turkish spelling pattern). Not identifying. | Optional: fix spelling. | Keep. |
| `aircraft_size_categories.csv`, `aircraft_noise_categories.csv` | 10 / 3 | None. | none | Keep. |
| `op_arrivals.csv` | 285 | **Real operational flights** from the AYT operation: THY 60, SXS 53, PGT 30, OHY 29, KKK 26, CAI 20; real Turkish tail numbers (`TCSUU`, `TCATD` ...), owners "Turk Hava Yollari A.O.", "SUNEXPRESS", "Atlasjet ...", terminals T2/D, dates 2026-08, handling agent codes. | Delete the file. | **Delete. Not read by any code** (no reference in `src/` or `tests/`; it is only embedded as a resource by the `Seeds\*.csv` glob). Highest-risk item. |
| `op_departures.csv` | 67 | Same as above (THY, PGT, KKK flights, `TC...` tails, `ESB`/`VKO` destinations). | Delete the file. | **Delete.** Not read by any code. |
| `airlines.csv` | **928** (was 5,652) | Contains real Turkish carriers (15 kept: THY, PGT, SXS, OHY, KKK, CAI ...). Name text for some rows has Turkish characters. | Keep as the generic world list (Job B done). | Done, see section 3. |
| `aircraft_types.csv` | **107** (was 663) | Old list had Turkish-registered variants (`B738W`...). | Replaced with generic types (Job B done). | Done. |
| `aircraft.csv` | **1,472** (was 28,177) | Old list held 729 `TC-` (Turkish) tails and real owners such as `OZEL UCAK - OZL`. | Replaced with fictional `QX` registrations (Job B done). | Done. |

### Seeders (`src/Flight/Aero.Flight.Migrations/Seeders`)

| Seeder | What it does | AYT / Turkey content | Suggestion |
|---|---|---|---|
| `ResourceSeeder` | Loads all CSVs above, adds missing rows only. | None itself. | Keep. |
| `FlightSeeder` (DEBUG only) | 800 arrivals and 850 departures, 87% linked; airlines from `airlines.csv`, airports from `airports.csv` except the home airport, resources from gates/counters/belts. | Terminals hard-coded `D`, `T1`, `T2`; home airport from the tenant (`AYT`); flight number prefix is the airline code (`THY 1000`). Aircraft lists now generic (Job B). | Change `_terminals` with `terminals.csv`. |
| `TestRulesSeeder` (DEBUG only) | 5 "Test:" rules (narrow body B73x/A32x, wide body B74x/A38x resources, no-passenger completion guard). | None. | Keep. |
| `RuleCatalogSeeder` | Rule field catalog. | None. | Keep. |
| `AeroConfigSeeder` | Config keys. | `Display.TimeZone` is copied from the tenant catalog (`Europe/Istanbul` today). Date format `dd/MM/yyyy`, `HH:mm`. | Follows the tenant time zone. |
| `IdentitySeeder` | Roles, permissions, and 3 demo users from `Seed:*` options (`admin`, a normal user, a read-only user). | Usernames, real names and passwords come from configuration, not from the repo. Not read in this review (user secrets are out of bounds). | Check `SeedOptions` defaults and the AppHost for names that identify the owner. |
| `JobScheduleSeeder` | Job schedule rows. | None. | Keep. |

---

## 2. Tenancy (`src/Tenancy/Aero.Tenant.Migrations`)

| Item | Rows | What identifies AYT / Turkey | Suggested replacement | Recommendation |
|---|---|---|---|---|
| Airport tenants in `Program.cs` | 2 | `("AYT", "AYT AIRPORT", "Europe/Istanbul")` and `("SAW", "SAW AIRPORT", "Europe/Istanbul")`. The tenant id is also the Flight home airport and the Scanner `AIRPORT_CODE`. | One tenant `ZMA` "Zeta Metro Airport", time zone `UTC`. A second demo tenant (`ZMB`) only if friends need two. | Replace. Existing tenant rows in the catalog keep `AYT`/`SAW` until edited (the upsert keys on the tenant id). |
| `Seeds/timezones.csv` | 448 | Generic IANA list. `Europe/Istanbul` is one of them. | none | Keep. |
| Tenant client apps | 3 per tenant | Created from secrets (not read). | none | Keep. |

---

## 3. Job B: airlines, aircraft types, aircraft (done)

### What changed

| File | Before | After |
|---|---|---|
| `airlines.csv` | 5,652 rows | **928 rows** |
| `aircraft_types.csv` | 663 rows | **107 rows** |
| `aircraft.csv` | 28,177 rows | **1,472 rows** |
| `FlightSeeder.cs` | 41 narrow / wide type codes of the old list | 9 narrow (`B733 B734 B736 B737 B738 B739 A319 A320 A321`), 3 wide (`B744 B748 A388`) |

### How the airlines were chosen

1. All 5,652 old rows were active, so activity did not separate them. 4,635 had no IATA code (mostly general-aviation and
   charter operators), 1,017 had one, and 926 had both IATA and ICAO codes.
2. Kept first: a hand-written list of about 170 well-known scheduled, low-cost, regional and cargo carriers, checked against
   the names in the file (American, United, Delta, Southwest, BA, Lufthansa, Air France, KLM, Emirates, Qatar,
   Singapore, Cathay, ANA, JAL, Qantas, FedEx, UPS and so on). A first list with some wrong codes was checked against the
   names, and the wrong ones were dropped.
3. Then filled with every other row that has **both** IATA and ICAO codes (the "real" scheduled airlines), rows whose IATA
   code is unique first. This made 928; the other rows (no ICAO or no IATA, placeholder rows `XX` and `YYY` "Test Airline",
   data vendors and hotel rows such as `HL`) were dropped. The cap of 1,000 was not needed.
4. Rows referenced elsewhere: no other seed or test depends on an airline row (see below). `THY`, `PGT`, `SXS`, `OHY`,
   `KKK` are still in the list, so the examples in `docs/Flight-Inbound-Message-Examples.md` keep working. The two
   rows with a parent airline (`ESQ`, `HFY`) point at themselves and are fine.
5. Kept list by country: US 107, RU 57, CA 34, GB 33, FR 29, DE 27 and so on; Turkey 15.

Not referenced elsewhere: the tests build their own data (they do not read the CSVs or call the seeders), the Flight
code has no airline literal, and `op_arrivals.csv` / `op_departures.csv` are read by nothing.

### Aircraft types (107)

Narrow body 24 (A318-A321, A19N/A20N/A21N, B712, B733-B739, B37M/B38M/B39M, B752/B753, MD82/88/90, BCS1/BCS3), regional jets 13
(E170/175/190/195, E290/295, CRJ2/7/9/X, F100, F70, SU95), turboprops 17 (ATR 42/72, Dash 8, Saab 340, Jetstream 41, B1900,
Dornier 328, EMB120, F50, Caravan, PC-12, Twin Otter), wide body 26 (A306/A310, A330/A340/A350, A380, B744/B748, B762-B764,
B772/B773/B77L/B77W, B787, MD11), cargo 5 (A124, B77F, B74F, B76F, A33F) and business jets 22 (Citation, Gulfstream,
Global, Challenger, Learjet, Falcon, Phenom, Hawker, HondaJet, PC-24). Columns: type code (= ICAO type designator),
IATA equipment code, ICAO code, size category by MTOW band (A-H, A380 = `J`), noise chapter (3 or 4), manufacturer,
model, MTOW and landing weight (kg, typical values, landing weight = 88% of MTOW), seats (typical two-class), bridge
required (`Y` for jets).

The type table has no gate, belt or counter columns. The requirement values come from `FlightSeeder.RequirementsFor`
(wide body = 4 counters, 2 gates, 2 arrival belts, 1 departure belt; others 2/1/1/1) and `TestRulesSeeder` (prefix rules
B73/A32 and B74/A38). The generated flights use `B73x`/`A32x` and `B744`/`B748`/`A388` only, so both stay consistent.
Note (existing behaviour): the rules do not match `A20N`, `B38M` or the 777/787/A33x/A35x types, so those get no
automatic resources.

### Aircraft (1,472)

Fictional registrations `QXA001` to `QXB473`: the `Q` series is not issued as an aircraft nationality mark, so these
cannot match a real tail. Every kept airline owns at least one aircraft; the 170 well-known carriers have 4 each (a few got a fifth or second one so that every type is used), cargo
airlines only freighters, others get 1. The mix per airline is random but fixed (seed 20261218) and covers all 107
types, at least 12 each of B744, B748 and A388 for the wide-body flights. `owner` is the airline name, size category and
seats follow the type.

### Verification (throwaway Postgres 17 container, removed afterwards)

* New seeds on an empty database: `ResourceSeeder` seeded 928 airlines, 107 types and 1,472 aircraft with all foreign keys
  valid, then `FlightSeeder` seeded 800 arrivals and 850 departures.
* Existing-database switch, see below: rehearsed on a database loaded with the old rows.

---

## 4. Existing databases: what they keep, and how to switch

### How seeding and links behave

* `ResourceSeeder` only **adds rows whose code is missing**. It never updates or deletes. This applies to airlines,
  aircraft types and aircraft alike. `FlightSeeder` does nothing at all if any flight exists ("Flights already seeded").
* So an existing tenant database that is migrated with the new build keeps **all 5,652 airlines, 663 aircraft types and
  28,177 aircraft** and gets the new rows added on top. Rehearsed result: airlines 5,652 (all new ones were already
  present), types 699 (36 new codes), aircraft 29,649 (old 28,177 + 1,472).
* The 71 type codes that old and new share (for example `B738`, `A320`) keep their **old values** (model text, MTOW, seats,
  size, `IsBridgeRequired`), since the seeder does not update.
* Foreign keys: `ArrivalFlight`/`DepartureFlight` point at `Aircraft`, `AircraftType` and `Airline` (two columns);
  `ArrivalCodeShare`/`DepartureCodeShare` and `Aircraft` point at `Airline`; `Aircraft` points at `AircraftType` (delete
  restricted); `Airline` points at its parent. Only `AirlineContact` and `AirlineLogo` cascade when an airline is deleted.
  All the others block the delete. The seasonal schedule flight tables have `AirlineCode`/`AircraftTypeCode` as plain
  columns without a foreign key.
* So old rows cannot simply be deleted: an old aircraft, type or airline that a flight, code share or aircraft still uses
  makes the delete fail. Existing demo flights, which were generated from the old list, use old aircraft and old airlines.
* Rows in the `*Audit` tables keep the history of old codes. FIDS and Scanner keep their own copies of flights and are
  not changed by any of this.

### Proposed switch (not run)

`docs/review/switch-existing-flight-db-to-generic-aircraft.sql` (generated from the new CSVs; one transaction):

1. Deploy the new build and run `Aero.Flight.Migrations` once, so the QX aircraft, new types and airlines exist. The
   script stops with an error if there are no QX aircraft.
2. The script then:
   * updates the shared type codes to the generic values;
   * moves every flight that uses an old aircraft or type to a fictional QX aircraft of the matching generic type (same
     code, or the type whose code equals the old type's ICAO code, so `B738W` becomes `B738`). Flights whose type has
     no match (for example old `ONSA`) lose the aircraft and the type; both columns are optional and the route, times
     and resources stay. The seasonal schedule flights get the same type mapping;
   * deletes all non-QX aircraft, all types outside the 107, and every airline outside the 928 that nothing uses;
   * **keeps an old airline that a flight, code share, seasonal flight or aircraft still uses** and lists it in the last
     result set. The owner can then delete those flights or accept the leftover airlines.
3. Alternative for a pure demo database: delete all flights and their child rows first, then run the script, then
   re-run `Aero.Flight.Migrations` so `FlightSeeder` rebuilds the 1,650 demo flights. Do not do this on a database
   with real flights. This path is not scripted.

Rehearsal (throwaway container, old data loaded from the old CSVs, 180 flights moved onto old aircraft, 5 flights on an
old airline `AAV`): before: airlines 5,652, types 699, aircraft 29,649, 180 flights on old aircraft. After: aircraft
1,472, types 107, airlines 929 (928 + `AAV`, kept because 5 flights use it), 0 flights on non-QX aircraft, all 1,650
flights still present, 50 flights with an unmatched type lost aircraft and type, `B738` has the generic model text.
Not rehearsed: the script on a database with a large flight history (the per-flight aircraft pick is a correlated
subquery; fine for thousands of flights, slow for millions), the `*Audit` tables, and live message consumers.

An EF migration was **not** added on purpose: it would run on every database, including real ones, and hard-codes a list.

---

## 5. Scanner (`src/Scanner`)

| Item | Rows | What identifies AYT / Turkey | Suggested replacement | Recommendation |
|---|---|---|---|---|
| `DataSeedService` companies | 4 | `Celebi` "Çelebi", `Tgs` "Turkish Ground Services", `Havas` "Havaş A.ş" are real Turkish ground-handling companies; `APT` "Airport Operator". | "Zeta Ground Services", "Metro Handling", "Aero Ramp Services"; keep `APT` "Airport Operator". | Replace. |
| `AIRPORT_CODE` system configuration | 1 | `"AYT"`. | `ZMA` (or read the tenant id). | Replace. |
| Roles, permissions, container types, bag remarks, status maps | about 40 | None. | none | Keep. |
| Seed users (`SeedInitialUsersAsync`) | configuration | Names come from configuration (not read). | check | Check config. |
| `Aero.Scanner.Mobile` (`appsettings.json`, README) | 2 files | `"Tenant": "AYT"`; README mentions tenants `AYT`, `SAW`; "Turkish/English strings" (`Localization/Strings.cs`). | Tenant `ZMA`; keep both languages or drop Turkish. | Replace tenant; Turkish strings are optional. |
| `Aero.Scanner.WebApp` | none found | | | |

## 6. TextMessageParser

| Item | What identifies AYT / Turkey | Suggestion |
|---|---|---|
| Seeds | None (no seed data or seeder). | Keep. |
| `Aero.TextMessageParser.Api/TextMessageParser.http` | `@tenant = AYT`. | `ZMA`. |

## 7. FIDS (`src/Fids`)

| Area | Rows | What identifies AYT / Turkey | Suggested replacement | Recommendation |
|---|---|---|---|---|
| `DisplayClientSeeder` (default display clients) | 27 display clients (the banks have 3 screens each) | All named for Terminal 1 (`T1_Dep_Hall`, `T1_Dep_Bank` x3, `T1_Arr_Hall`, `T1_Arr_Bank` x3, `T1_Gate_08`-`12`, `T1_Arr_Belt_101`-`104`, `T1_Dep_Belt_101`-`104`, `T1_Counter_101`-`110`), location text `Terminal 1`; the codes match the AYT gates/counters/belts. | Follow the new layout: `A_Dep_Hall`, `B_Gate_B01` ... location `Terminal B`. | Replace together with `gates.csv`, `counters.csv`, belts. Old rows stay in an existing database (seeder adds/updates by name, never deletes). |
| `ScreenTextsTurkish.cs`, `BuiltInLanguages.cs` | 1 of 3 built-in languages (`en`, `tr` "Türkçe", `ar`) | A complete Turkish screen-text set is seeded into every airport database. | Keep as a multi-language demo, or drop `tr` and keep `en` + `ar`. Not identifying on its own, but a strong hint together with the rest. | Owner decision. |
| `ScreenTextsArabic.cs` | 1 | Not Turkey; needs review (noted in memory). | Keep. | Keep. |
| `ScreenDesignKit/sample-data/*.json` (5 files) | 5 files, 16-35 lines each | `arrivals.json`/`departures.json`: airline "Turkish Airlines" (`TK`), route `IST` "Istanbul", country "Turkey", terminal `T1`, belt/counter/gate codes of the AYT layout. `belt.json`, `counter.json`, `gate.json`: `T1`. | Fictional airlines (for example "Zeta Air" `ZA`), route `ZMB` "Metro North", country "Zetaland", terminal `A`/`B`. | Replace. These are public sample data that screen designers copy. |
| `Pages/Admin/ScreenDesigns.razor` | 6 help URLs | `/screen/?tenant=AYT&name=T1_Dep_Hall` and five more. | `tenant=ZMA&name=A_Dep_Hall`. | Replace. |
| `Pages/Admin/Settings.razor`, `Settings/SettingsService.cs` | 2 texts | Example time zone `Europe/Istanbul` in a help text and an error message. | `Europe/London` or `UTC`. | Replace. |
| `BaseScreenDesigns/standard` (design.json, html, css, js) | 4 files | None found (generic Standard design). | none | Keep. |
| `wwwroot/demo/*.html` | 5 pages | None found. | none | Keep. |
| `Aero.Fids.Web/wwwroot/sdk/v1/fids-client.js` | 1 | None found. | none | Keep. |
| Airline logos and images | 0 | None in the repo. `Fids:AirlineImagesPath` is empty and `AirlineImageEndpoints` reads files from that folder at run time; `AirlineLogo` table in Flight is not seeded. `favicon.png` only. | none | Keep. Do not commit logo files of real airlines. |
| `FidsIdentitySeeder` | 1 admin user | Username `admin`, name "System Administrator" (defaults in `SeedOptions`); password comes from configuration. | none | Keep. |
| `FidsSettingSeeder` | 1 setting | Copies the tenant time zone. | follows tenant | Keep. |
| `FieldMappingSeeder`, `StatusMappingSeeder` | a few dozen each | None (flight field paths and status codes). | none | Keep. |
| Tests (`Aero.Fids.Tests`) | many | Use `AYT`, `T1`, `TK`, `IST` and so on as test data. | Not user-facing. | Optional, low priority. |

## 8. Other places

| Place | Content | Suggestion |
|---|---|---|
| `docs/Flight-Inbound-Message-Examples.md` (has uncommitted owner edits, not touched) | header `tenant = AYT` (or `SAW`), airline codes `THY`/`SXS`/`TK`/`XQ`. | Use `ZMA` and a generic airline. |
| `docs/review/*.md` | A few mentions of AYT/SAW. | Replace when convenient. |
| `src/Scanner/Aero.Scanner.Mobile/README.md` | `AYT`, `SAW`. | Replace. |
| Test projects (`tests/`) | About 40 files use `AYT`, `THY`, `TK`, `SAW` as sample data (Flight, Scanner, FIDS, Messaging tests). | Not user-facing; leave unless a clean-room repo is wanted. |
| `src/Aspire/Aero.AppHost` | Not reviewed in depth (owner has uncommitted changes there); contains no `AYT` string. | none |

## Summary of recommendations (in order of exposure)

1. Delete `op_arrivals.csv` and `op_departures.csv` (real AYT flights with real tails; unused by code).
2. Replace the tenant list (`AYT`, `SAW`, `Europe/Istanbul`) with the fictional airport, with matching rows in `airports.csv` and `countries.csv` (the "domestic" country).
3. Replace terminals, gates, counters, belts, parking positions and the FIDS display clients together (they reference each other by code).
4. Replace Scanner companies and `AIRPORT_CODE`; FIDS sample data and help URLs; the two Turkish remarks.
5. Decide on the Turkish screen language and Turkish strings in the Scanner mobile app.
6. Switch existing databases with the SQL in `docs/review/switch-existing-flight-db-to-generic-aircraft.sql`.

---

## 9. Follow-up: Flight and FIDS switched to the fictional airport ZMA (done)

The owner chose to replace the AYT identity in Flight and FIDS. Scanner, Scanner mobile and TextMessageParser were left
as they are (list at the end of this section). Sections 1 to 8 above describe the state before this follow-up.

### What changed

| Area | Change |
|---|---|
| Tenant list (`Aero.Tenant.Migrations/Program.cs`) | `AYT` and `SAW` replaced by one tenant `ZMA` "Zeta Metro Airport", time zone `UTC` |
| `airports.csv` | added `ZMA` and `ZMB` (country `ZZ`, domestic); the 61 Turkish airports are now country type `I` |
| `countries.csv` | added `ZZ` ZETALAND (type `D`, the only domestic country); `TR` is now `I` |
| `terminals.csv` | `A` Domestic Terminal, `B` International Terminal (was `D`, `T1`, `T2`) |
| `gates.csv` | 20 gates `A01`-`A06`, `B01`-`B14` |
| `counters.csv` | 60 counters `01`-`60` (A 16 + 1, B 43), descriptions Island 1-5, VIP 1-2, Oversize |
| `arrival_belts.csv` / `departure_belts.csv` | `A1`-`A4`, `B1`-`B8` / `A1`-`A2`, `B1`-`B24` |
| `parkingpositions.csv` | 56 positions `P01`-`P40`, `T01`-`T12`, `C01`-`C04` (cargo) |
| `op_arrivals.csv`, `op_departures.csv` | deleted (real AYT flights; nothing read them) |
| `remarks.csv` | removed `RESA` (Turkish text) and `TRSFR` ("Transfer to Intranet"); nothing in the code uses these two codes |
| `FlightSeeder` | `_terminals` is `A`, `B`; the rules in `TestRulesSeeder` are unchanged (they match on aircraft type) |
| FIDS `DisplayClientSeeder` | 27 display clients now `B_Dep_Hall`, `B_Dep_Bank`, `B_Arr_Hall`, `B_Arr_Bank`, `B_Gate_B01`-`B05`, `B_Arr_Belt_B1`-`B4`, `B_Dep_Belt_B1`-`B4`, `B_Counter_17`-`26`; location "Terminal B"; codes match the Flight seeds |
| FIDS help URLs (`ScreenDesigns.razor`) | the six examples now use `tenant=ZMA` and the `B_*` names |
| FIDS sample data (5 JSON files) | airline "Zeta Air" `ZA`, route `ZMB` "Zeta North", country "Zetaland", terminals `A`/`B` |
| Time zone examples | `Europe/Istanbul` replaced by `Europe/London` in FIDS Settings help and error text and the Shared `Timezone` comment |
| Tests (Flight, FIDS) | `AYT`/`SAW`/`IST`/`TR`/Istanbul/Ankara/Turkish Airlines test data replaced by `ZMA`/`ZMB`/`ZZ`/Nairobi (a UTC+3 zone without daylight saving, so the time arithmetic is unchanged)/Zeta Air |
| Docs | `docs/Flight-Inbound-Message-Examples.md` (tenant `ZMA`, airline `BAW`/`BA`, terminals `A`/`B`; the Quick test set section is kept), `docs/Flight-Event-Contract-Examples.md`, the four `docs/review/*status.md` files |

### Turkish content removed (Flight and FIDS)

* The built-in **Turkish language** of FIDS: `ScreenTextsTurkish.cs` (87 lines of texts) deleted and the `tr` / "Türkçe" entry removed
  from `BuiltInLanguages`. A new FIDS database now gets English (the catalog itself) and Arabic only. The mechanism is
  unchanged: an admin can still add any language. The tests that used `tr` as the second language now create French
  (`fr`) as an admin language.
* The Turkish remark `RESA` ("RESA ya transfer olacak uçuşlar").
* Turkish counter descriptions (`UZUN`, `KISA`, `CIP KONTUAR`, `1. ADA`) and Turkish country-name spelling are gone with the new `counters.csv`; `countries.csv` still has `TR` "TURKIYE" as a normal international country.
* Flight had no other Turkish strings. Arabic stays (not Turkey-specific).

### Tenant id is a key: what that means for existing deployments

The tenant id `ZMA` is not a label. It is the key of the tenant catalog row, the name of the databases
(`ZMA_AERO_FLIGHT`, `ZMA_AERO_FIDS`, ...), the home airport code (`FLIGHT.HomeAirport`), the `tenant` header of every
inbound message and every token, the RabbitMQ routing key and queue names, and the client apps (`Aero.Fids`,
`Aero.Scanner`, `Aero.TextMessageParser`) are tied to it. A tenant cannot be renamed in place.

* **A fresh database is the only sensible path** for the ZMA identity. Run the tenant, Flight and FIDS migrations on an
  empty server (or with new database names); they create `ZMA`, its databases, the layout, the 1,650 demo flights
  (DEBUG build) and the FIDS screens. Rehearsed below.
* An existing deployment keeps its `AYT`/`SAW` tenant rows: the tenant migrations only upsert the tenants in the list, they never
  delete. Flight, FIDS and Scanner migrations loop over every **active** tenant, so they keep migrating `AYT` and `SAW`.
  To retire them after `ZMA` exists, in the tenant catalog database:
  `UPDATE "Tenant" SET "IsActive" = false WHERE "Id" IN ('AYT', 'SAW');` (not run; the databases `AYT_AERO_*` stay on disk and can be dropped by hand).
* Keeping an old `AYT` database under the old name and only cleaning it is possible but leaves the home airport, terminals,
  gates, counters, belts and flights as they were. `switch-existing-flight-db-to-generic-aircraft.sql` (section 4) switches
  its aircraft, types and airlines; `switch-existing-fids-db-remove-turkish-and-t1.sql` removes the Turkish language and the
  `T1_*` display clients. Neither touches the layout, because flights and resource assignments reference the old codes.
* Scanner (see below) still has `AIRPORT_CODE=AYT` as its seed, so a ZMA Scanner database seeded as it is would say `AYT`.

### Verification

* `dotnet build Aero.slnx`: 0 warnings, 0 errors. Tests: Architecture 7/7, Flight 254 passed + 1 skipped of 255, FIDS 230/230, Scanner 340/340, Gateway 19/19.
* Fresh throwaway stack (own Postgres and RabbitMQ containers, removed afterwards; not the AppHost): tenant, Flight and FIDS migrations
  seeded the `ZMA` tenant, the new layout (2 terminals, 20 gates, 60 counters, 12 arrival belts, 56 park positions, 928 airlines,
  1,472 aircraft, 800 arrivals); Flight API, gateway, Flight Web and FIDS Web started. A headless Chrome signed in to Flight Web as the
  seeded admin (tenant `ZMA`) and the Ops Desk showed 538 flights scheduled today (265 arrivals, 273 departures); the FIDS
  screens `B_Dep_Hall`, `B_Arr_Hall` and `B_Gate_B01` rendered flights with `A`/`B` gates and belts and check-in counters.

### Still AYT or Turkey (left on purpose: Scanner, Scanner mobile, TextMessageParser)

| Place | What it would need |
|---|---|
| `src/Scanner/Aero.Scanner.Migrations/DataSeedService.cs` | companies `Celebi`, `Tgs` "Turkish Ground Services", `Havas` "Havaş A.ş" to generic names; `AIRPORT_CODE` `"AYT"` to `ZMA` (or the tenant id) |
| `src/Scanner/Aero.Scanner.Migrations/DataSeedFakerService.cs` | one `AYT`/Turkey reference in the fake data |
| `src/Scanner/Aero.Scanner.Mobile/appsettings.json` and `README.md` | `"Tenant": "AYT"`; README names tenants `AYT`, `SAW`; "Turkish/English strings" (`Localization/Strings.cs`) |
| `src/TextMessageParser/Aero.TextMessageParser.Api/TextMessageParser.http` | `@tenant = AYT` |
| `tests/Aero.Scanner.Tests`, `Aero.TextMessageParser.Api.Tests`, `Aero.Shared.Messaging.Tests` | about 120 uses of `AYT`, `SAW`, `THY`, `TK`, `IST` as sample data (not user-facing) |
| `src/Flight/.claude/skills/*.md` | UI mock-ups mention "Terminal 1" (developer notes) |
| Real airports | the world airport list keeps AYT, SAW, IST and the other Turkish airports as ordinary international airports (public data) |
