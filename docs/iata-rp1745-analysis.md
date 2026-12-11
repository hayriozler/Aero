# IATA RP 1745 — Baggage Information Messages Analysis

**Source:** IATA Passenger Services 30th Edition, RP 1745
**Codebase:** Aero TextMessageParser (`D:\SourceCodes\Z&M\Aero\src\TextMessageParser`)
**Date:** 2026-12-11

---

## Table of Contents

1. [Message Types Overview](#1-message-types-overview)
2. [Element Data Dictionary Summary](#2-element-data-dictionary-summary)
3. [Per-Message Element Reference](#3-per-message-element-reference)
4. [Missing Message Types](#4-missing-message-types)
5. [Bugs Found](#5-bugs-found)
6. [Minor Issues](#6-minor-issues)

---

## 1. Message Types Overview

| Message | Full Name | Spec Section | Implemented | Status |
|---------|-----------|:------------:|:-----------:|--------|
| BTM | Baggage Transfer Message | 3 | NO | Missing |
| BSM | Baggage Source Message | 4 | YES | Has bugs |
| BSM CHG | BSM Change | 4 | YES | Inherits BSM bugs |
| BSM DEL | BSM Delete | 4 | YES | Inherits BSM bugs |
| BPM | Baggage Processed Message | 5 | YES | **Major bug** |
| BUM | Baggage Unload Message | 6 | YES | Has extra elements |
| BNS | Baggage Not Seen Message | 7 | NO | Missing |
| BCM/BAM | Baggage Acknowledgement | 8.7.1 | NO | Missing |
| BCM/FOM | Flight Open Message | 8.7.2 | YES | OK |
| BCM/FCM | Flight Closed Message | 8.7.3 | YES | OK |
| BCM/FMM | Final Match Message | 8.7.4 | NO | Missing |
| BCM/DBM | Delete Baggage Message | 8.7.5 | YES | OK |
| BMM | Baggage Manifest Message | 9 | NO | Missing |
| BRQ | Baggage Request Message | 10 | NO | Missing |

---

## 2. Element Data Dictionary Summary

| Element | Name | Construction | Description |
|---------|------|-------------|-------------|
| .A | Message Acknowledgement Details | `.A/<SenderRefNo>/<MsgType [Status]>/<ACK\|NAK>[/<FreeText>]` | Acknowledges receipt of a baggage message |
| .B | Baggage Irregularities | `.B/<StatusCode>/<TagNumber><ConsecutiveTags>` | Reports bags not loaded due to irregularities (NAL/OFF/UNS/OND/ONA) |
| .C | Corporate or Group Name | `.C/<Name>` | Corporate or group name of passenger |
| .D | Baggage Check-In Details | `.D/<LocationId>[/<LocationDesc>]/<Date>/<Time>[/<CarriageMedium>][/<TransportId>]` | Where/when bag was checked in (HOME, HOTC, TRST, etc.) |
| .E | Baggage Exception Data | `.E/<ExceptionCode>` | Special handling codes (RUSH, SPEQ, CREW, VIP, IROP, etc.) |
| .F | Outbound Flight Information | `.F/<AirlineFlight>/<Date>/<Destination>[/<Class>]` | Outbound/connecting flight details |
| .G | Ground Transport | `.G[/<EarliestDelivery>][/<LatestDelivery>]/<Address>` | Delivery address for ground transport at destination |
| .H | Handling Location | `.H[/<Terminal>][/<BayPier>][/<GateStandClaim>]` | Terminal, bay/pier, gate/stand handling info |
| .I | Inbound Flight Information | `.I/<AirlineFlight>/<Date>/<Origin>[/<Class>]` | Inbound/delivering flight details |
| .J | Processing Information | `.J/<SecondaryCode>[/<AgentId>][/<ScannerId>][/<Date>][/<Time>][/<ReadLocation>][/<SendLocation>]` | BPM-specific: who/where/when baggage was processed |
| .K | Default Message Printer | `.K/<PrinterId>` | Default printer for the message |
| .L | Automated PNR Address | `.L/<PnrAddress>` | Passenger Name Record locator |
| .M | *Unused* | — | — |
| .N | Baggage Tag Details | `.N/<TagNumber><ConsecutiveTags>` | 10-digit tag number + count of consecutive tags |
| .O | Onward Flight Information | `.O/<AirlineFlight>/<Date>/<Destination>[/<Class>]` | Onward connecting flight details |
| .P | Passenger Name | `.P/[<Count>]<Surname>[/<GivenName>][/<AdditionalNames>]` | Passenger name and party size |
| .Q | Load Sequence Number | `.Q/<SequenceNumber>` | Loading order sequence (mandatory when .U is present) |
| .R | Internal Airline Data | `.R/<FreeText>` | Free text for internal airline use |
| .S | Reconciliation Data | `.S/<AuthToLoad>[/<Seat>][/<PaxStatus>][/<SeqNo>][/<SecurityNo>][/<ProfileStatus>][/<AuthToTransport>][/<BagTagStatus>]` | Reconciliation and boarding data |
| .T | Baggage Tag Printer ID | `.T/<PrinterId>` | Tag printer identification |
| .U | Loading Data | `.U[/<StowageDeviceId>][/<Compartment>][/<BagType>][/<Class>][/<Destination>][/<Sealed>][/<ConnAirlineFlight>][/<ConnDate>][/<ConnDestination>]` | Container/ULD loading details |
| .V | Version & Supplementary Data | `.V/<Version><SourceIndicator><Airport>[/<PartNo>][/<MsgRefNo>][/<AckRequest>][/<Encryption>]` | Message version, source, airport, acknowledgement |
| .W | Pieces, Weight, Dimensions | `.W/<Indicator>/<BagCount>/<CheckedWt>[/<UncheckedWt>][/<Unit>/<L>/<W>/<H>][/<BagTypeCode>]` | Weight in K(kg)/L(lbs)/P(pieces only), dimensions |
| .X | Baggage Security Screening | `.X[/<Instruction>][/<Result>][/<Reason>][/<Method>][/<Autograph>][/<FreeText>]` | Security screening status (SEL/NON, CLR/REJ/UCL) |
| .Y | Frequent Traveller Number | `.Y/<FFPNumber>[/<TierInfo>]` | Frequent flyer program details |
| .Z | *Unused* | — | — |

---

## 3. Per-Message Element Reference

Legend: **M** = Mandatory, **C** = Conditional, **O** = Optional, *multi* = may repeat

### 3.1 BTM — Baggage Transfer Message (Section 3) — NOT IMPLEMENTED

Purpose: Provides details of baggage on an incoming flight to be transferred to receiving carrier.

| Order | Element | Req | Multi | Description |
|:-----:|---------|:---:|:-----:|-------------|
| 1 | .V | M | | Version, Source (always 'T' for transfer), Airport |
| 2 | .I | M | | Inbound flight (delivering carrier) |
| 3 | .F | M | | Outbound flight (receiving carrier) |
| 4 | .N | M | yes | Baggage tag details |
| 5 | .D | O | | Check-in location details |
| 6 | .W | O | | Pieces and weight data |
| 7 | .O | C | yes | Onward flight (mandatory when data available) |
| 8 | .P | M | yes | Passenger name |
| 9 | .Y | O | | Frequent traveller number |
| 10 | .C | O | | Corporate or group name |
| 11 | .L | O | | Automated PNR address |
| 12 | .E | O | yes | Baggage exception data |
| 13 | .R | O | yes | Internal airline data |
| 14 | .X | O | | Security screening |

Change of status: **DEL** (delete/cancel transfer record)

Minimum BTM example:
```
BTM
.V/1TORD                  — Transfer bag at ORD
.I/KL318/16APR/AMS        — Inbound from AMS on KL318
.F/UA423/16APR/DEN        — Transfer to UA423 to DEN
.N/0074123456003          — 3 bags starting with 0074123456
.P/LECHLAK/D              — Passenger name
ENDBTM
```

### 3.2 BSM — Baggage Source Message (Section 4) — IMPLEMENTED

Purpose: Provides information for processing baggage by automated baggage systems.

| Order | Element | Req | Multi | Description |
|:-----:|---------|:---:|:-----:|-------------|
| 1 | .V | M | | Version, source indicator (L/T/X/R), airport |
| 2 | .F | C | | Outbound flight — mandatory for originating/transfer; NOT used for terminating |
| 3 | .I | C | | Inbound flight — mandatory for terminating; mandatory for transfer when available |
| 4 | .O | C | yes | Onward flight — mandatory if onward connections exist |
| 5 | .N | M | yes | Baggage tag details |
| 6 | .D | O | | Check-in location details |
| 7 | .S | C | | Reconciliation data — mandatory if used for reconciliation |
| 8 | .H | O | | Handling location |
| 9 | .W | O | | Pieces, weight, dimensions |
| 10 | .P | C | yes | Passenger name |
| 11 | .G | O | yes | Ground transport / delivery address |
| 12 | .Y | O | | Frequent traveller number |
| 13 | .C | O | | Corporate or group name |
| 14 | .L | O | | Automated PNR address |
| 15 | .T | O | | Baggage tag printer ID |
| 16 | .K | O | | Default message printer |
| 17 | .E | O | yes | Baggage exception data |
| 18 | .R | O | yes | Internal airline data |
| 19 | .X | O | | Security screening |

Change of status: **CHG** (update record), **DEL** (delete record)

Source indicators: **L** = Local (originating), **T** = Transfer, **X** = Terminating, **R** = Remote check-in

Minimum BSM example (sortation):
```
BSM
.V/1TZRH                  — Transfer bag at ZRH
.F/SR101/18APR/JFK/F      — Outbound SR101 to JFK, F-class
.N/0085123456003          — 3 bags
ENDBSM
```

Minimum BSM example (terminating):
```
BSM
.V/1XPIT                  — Terminating bag at PIT
.I/US817/05DEC/FRA/J      — Inbound from FRA
.N/5037155090005          — 5 bags
.P/2PAGE/L/B              — Passenger name
.L/XSEA7B                 — PNR address
ENDBSM
```

### 3.3 BPM — Baggage Processed Message (Section 5) — IMPLEMENTED (WRONG ELEMENTS)

Purpose: Tracks ground transportation, baggage sortation and loading process.

| Order | Element | Req | Multi | Description |
|:-----:|---------|:---:|:-----:|-------------|
| 1 | .V | M | | Version and supplementary data |
| 2 | .K | O | | Default message printer |
| 3 | .J | O | | Processing information (agent, scanner, location, time) |
| 4 | .F | C | yes | Outbound flight — mandatory for reconciliation/sortation |
| 5 | .U | O | yes | Loading data (container/ULD details) |
| 6 | .N | C | yes | Baggage tag details |
| 7 | .B | C | yes | Baggage irregularities (NAL/OFF/UNS) |
| 8 | .Q | C | yes | Load sequence number — mandatory when .U present |
| 9 | .I | O | yes | Inbound flight |
| 10 | .O | O | yes | Onward flight |
| 11 | .S | O | yes | Reconciliation data |
| 12 | .W | O | | Pieces, weight, dimensions |
| 13 | .P | O | yes | Passenger name |
| 14 | .Y | O | | Frequent traveller number |
| 15 | .C | O | | Corporate or group name |
| 16 | .L | C | | Automated PNR address |
| 17 | .E | O | yes | Baggage exception data |
| 18 | .R | O | yes | Internal airline data |
| 19 | .X | O | | Security screening |

Key BPM-specific elements (not in BSM): **.J** (Processing Info), **.U** (Loading Data), **.B** (Baggage Irregularities), **.Q** (Load Sequence)

### 3.4 BUM — Baggage Unload Message (Section 6) — IMPLEMENTED

Purpose: Instruction to unload or not to load specific baggage.

| Order | Element | Req | Multi | Description |
|:-----:|---------|:---:|:-----:|-------------|
| 1 | .V | M | | Version and supplementary data |
| 2 | .K | O | | Default message printer |
| 3 | .F | M | | Outbound flight (which flight to unload from) |
| 4 | .U | O | yes | Loading data (container/location) |
| 5 | .N | M | yes | Baggage tag details |
| 6 | .I | O | | Inbound flight |
| 7 | .O | O | yes | Onward flight |
| 8 | .Q | C | yes | Load sequence number — mandatory when .U present |
| 9 | .S | O | yes | Reconciliation data |
| 10 | .P | C | yes | Passenger name |
| 11 | .Y | O | | Frequent traveller number |
| 12 | .C | O | | Corporate or group name |
| 13 | .L | O | | Automated PNR address |
| 14 | .E | O | yes | Baggage exception data |
| 15 | .R | O | yes | Internal airline data |
| 16 | .X | O | | Security screening |

BUM may NOT be partitioned.

Minimum BUM example:
```
BUM
.V/1LFRA                  — Local bag in FRA
.F/UA941/27MAY/ORD/J      — Outbound UA941 to ORD
.N/0016170357001          — 1 bag
.N/0016170421001          — 1 bag
ENDBUM
```

### 3.5 BNS — Baggage Not Seen Message (Section 7) — NOT IMPLEMENTED

Purpose: Proactive notification that boarded passengers' baggage will NOT be carried on the flight.

| Order | Element | Req | Multi | Description |
|:-----:|---------|:---:|:-----:|-------------|
| 1 | .V | M | | Version and supplementary data |
| 2 | .F | M | | Outbound flight |
| 3 | .O | C | yes | Onward flight — mandatory when data available |
| 4 | .N | M | yes | Baggage tag details (the missing bags) |
| 5 | .P | C | yes | Passenger name — mandatory when available |
| 6 | .L | C | | PNR address — mandatory when available |
| 7 | .W | O | | Pieces and weight data |
| 8 | .Y | C | | Frequent traveller — mandatory when available |
| 9 | .C | C | | Corporate or group name — mandatory when available |
| 10 | .R | O | yes | Internal airline data |

Minimum BNS example:
```
BNS
.V/1TCDG                  — Transfer bags at CDG
.F/AF912/30APR/AMS/C      — Outbound AF912 to AMS
.N/0037123456002          — 2 missing bags
.P/CLOVER/LMR             — Passenger name
.L/U52I91                 — PNR address
ENDBNS
```

### 3.6 BCM/BAM — Baggage Acknowledgement Message (Section 8.7.1) — NOT IMPLEMENTED

Purpose: Confirms receipt of a baggage message when sender requested acknowledgement.

| Order | Element | Req | Multi | Description |
|:-----:|---------|:---:|:-----:|-------------|
| 1 | .V | M | | Version and supplementary data |
| 2 | .A | M | | Acknowledgement details (ref no, msg type, ACK/NAK) |
| 3 | .R | O | | Internal airline data |

Example:
```
BCM
BAM
.V/1TLHR                  — Transfer bag at LHR
.A/BA2190123/BSM/ACK      — Positive acknowledgement to BSM
ENDBCM
```

### 3.7 BCM/FOM — Flight Open Message (Section 8.7.2) — IMPLEMENTED (OK)

Purpose: Advise baggage system that flight processing is ready to begin.

| Order | Element | Req | Multi | Description |
|:-----:|---------|:---:|:-----:|-------------|
| 1 | .V | M | | Version and supplementary data |
| 2 | .F | M | | Outbound flight |
| 3 | .H | O | | Handling location |
| 4 | .R | O | yes | Internal airline data |

### 3.8 BCM/FCM — Flight Closed Message (Section 8.7.3) — IMPLEMENTED (OK)

Purpose: Advise baggage system that flight processing is complete.

| Order | Element | Req | Multi | Description |
|:-----:|---------|:---:|:-----:|-------------|
| 1 | .V | M | | Version and supplementary data |
| 2 | .F | M | | Outbound flight |

### 3.9 BCM/FMM — Final Match Message (Section 8.7.4) — NOT IMPLEMENTED

Purpose: Indicates bags loaded without authorization (no-shows) or authorized but not loaded.

| Order | Element | Req | Multi | Description |
|:-----:|---------|:---:|:-----:|-------------|
| 1 | .V | M | | Version and supplementary data |
| 2 | .F | M | yes | Outbound flight |
| 3 | .B | C | yes | Baggage irregularities (NAL/UNS) |

Example:
```
BCM
FMM
.V/1LFRA//LH3348001/A    — Local bags in FRA, ack requested
.F/LH3348/20MAR/GVA       — Flight LH3348 to GVA
.B/NAL/0220348087001       — Loaded, not authorized — offload
.B/UNS/0074123456001       — Authorized but not seen
ENDBCM
```

### 3.10 BCM/DBM — Delete Baggage Message (Section 8.7.5) — IMPLEMENTED (OK)

Purpose: Warns that sortation/reconciliation data for a flight is about to be revalidated.

| Order | Element | Req | Multi | Description |
|:-----:|---------|:---:|:-----:|-------------|
| 1 | .V | M | | Version and supplementary data |
| 2 | .F | M | | Outbound flight |

### 3.11 BMM — Baggage Manifest Message (Section 9) — NOT IMPLEMENTED

Purpose: Informs downline stations of actual detailed baggage loading of a flight.

| Order | Element | Req | Multi | Description |
|:-----:|---------|:---:|:-----:|-------------|
| 1 | .V | M | | Version and supplementary data |
| 2 | .K | O | | Default message printer |
| 3 | .I | M | | Inbound flight (from where) |
| 4 | .U | C | yes | Loading data — mandatory when container info known |
| 5 | .F | C | yes | Outbound flight — when bags are transferring |
| 6 | .H | O | | Handling location |
| 7 | .N | M | yes | Baggage tag details |
| 8 | .W | O | | Pieces and weight |
| 9 | .Q | C | yes | Load sequence — mandatory when .U present |
| 10 | .O | C | yes | Onward flight |
| 11 | .P | C | yes | Passenger name — when known |
| 12 | .Y | O | | Frequent traveller number |
| 13 | .C | O | | Corporate or group name |
| 14 | .L | C | | Automated PNR address |
| 15 | .E | O | yes | Baggage exception data |
| 16 | .R | O | yes | Internal airline data |
| 17 | .X | O | | Security screening |

### 3.12 BRQ — Baggage Request Message (Section 10) — NOT IMPLEMENTED

Purpose: Request information or permission for baggage processing (e.g., re-tagging, copy tag).

| Order | Element | Req | Multi | Description |
|:-----:|---------|:---:|:-----:|-------------|
| 1 | .V | M | | Version and supplementary data |
| 2 | .A | O | | Message acknowledgement details |
| 3 | .F | C | | Outbound flight — mandatory when available |
| 4 | .I | C | | Inbound flight — mandatory when available |
| 5 | .O | C | yes | Onward flight — mandatory when available |
| 6 | .N | C | yes | Baggage tag details — mandatory when available |
| 7 | .D | C | | Check-in details |
| 8 | .H | M | | Handling location (always required) |
| 9 | .P | C | yes | Passenger name — mandatory when available |
| 10 | .Y | C | | Frequent traveller — mandatory when available |
| 11 | .C | C | | Corporate or group name |
| 12 | .L | C | | Automated PNR address |
| 13 | .T | C | | Tag printer ID — mandatory when available |
| 14 | .E | C | | Exception data — mandatory for copy tag request |

Example (copy tag request):
```
BRQ
.V/1LZRH                  — Local bag at ZRH
.F/LH4210/18APR/JFK/Y     — Outbound flight
.N/0085123456001           — Bag tag number
.H/T4/GREEN/K150           — Handling location
.E/CPY                     — Copy tag request
ENDBRQ
```

---

## 4. Missing Message Types

Six message types defined in RP 1745 have no parser implementation. Constants exist in `Consts.cs` for BTM, BNS, BRQ, FMM, BMM (but NOT for BAM).

### 4.1 BTM — Baggage Transfer Message
- **Impact:** Cannot parse transfer instructions between carriers at transit points
- **Elements needed:** .V, .I, .F, .N, .D, .W, .O, .P, .Y, .C, .L, .E, .R, .X (all already implemented as domain models)
- **Also needs:** DEL change-of-status variant (BTM DEL)

### 4.2 BNS — Baggage Not Seen Message
- **Impact:** Cannot parse proactive "bags not loaded" notifications for mishandled baggage tracking
- **Elements needed:** .V, .F, .O, .N, .P, .L, .W, .Y, .C, .R (all already implemented)

### 4.3 BCM/BAM — Baggage Acknowledgement Message
- **Impact:** Cannot parse ACK/NAK responses to messages that requested acknowledgement
- **Elements needed:** .V, .A, .R (all already implemented)
- **Missing from Consts.cs:** `BAM` constant not defined

### 4.4 BCM/FMM — Final Match Message
- **Impact:** Cannot parse gate no-show / unauthorized-load reports
- **Elements needed:** .V, .F, .B (all already implemented)
- **Note:** `FMM` constant IS defined in Consts.cs

### 4.5 BMM — Baggage Manifest Message
- **Impact:** Cannot parse actual loading manifests sent to downline stations
- **Elements needed:** .V, .K, .I, .U, .F, .H, .N, .W, .Q, .O, .P, .Y, .C, .L, .E, .R, .X (all already implemented)

### 4.6 BRQ — Baggage Request Message
- **Impact:** Cannot parse re-tagging/copy-tag requests from baggage handling systems
- **Elements needed:** .V, .A, .F, .I, .O, .N, .D, .H, .P, .Y, .C, .L, .T, .E (all already implemented)

---

## 5. Bugs Found

### BUG 1 (Critical): BPM parser uses BSM element table

**File:** `Parsers/Messages/Bsms/BpmParser.cs:9`
**File:** `Parsers/Messages/Bsms/BsmParserBase.cs:13-34`

`BpmParser` extends `BsmParserBase` and uses the BSM element sequence. The comment says "Same element table as the BSM" — this is **incorrect** per RP 1745 Section 5.5.

**Elements BPM should have but code does NOT support:**
| Element | Req | Purpose |
|---------|-----|---------|
| .J | Optional | Processing Information (agent, scanner, location, time) |
| .U | Optional | Loading Data (container/ULD) |
| .B | Conditional | Baggage Irregularities (NAL/OFF/UNS) |
| .Q | Conditional | Load Sequence Number |

**Elements BSM has that BPM should NOT have:**
| Element | In BSM | In BPM |
|---------|--------|--------|
| .D | Optional | N/A |
| .G | Optional | N/A |
| .T | Optional | N/A |
| .H | Optional | N/A |

**Requirement differences (code vs spec):**
| Element | Code (via BSM) | BPM Spec |
|---------|---------------|----------|
| .F | Mandatory | Conditional |
| .N | Mandatory | Conditional |
| .I | Conditional | Optional |
| .O | Conditional | Optional |
| .S | Conditional | Optional |
| .P | Conditional | Optional |
| .L | Optional | Conditional |

**Consequence:** BPM messages with .J, .U, .B, or .Q elements will be rejected as unknown elements. BPM messages without .F or .N will be rejected as missing mandatory elements even though they're only Conditional in the BPM spec.

### BUG 2 (High): BSM marks .F as Mandatory but spec says Conditional

**File:** `Parsers/Messages/Bsms/BsmParserBase.cs:17`

```csharp
new(Consts.F, ElementRequirement.Mandatory, IsMultiple: false, OrderRank: 1),
```

RP 1745 Section 4.5 defines .F as **Conditional** for BSM:
- Section 4.7.3: ".F is mandatory for originating and transfer baggage. It is **not used for terminating baggage**."

Since `.F` is in `EssentialElements` AND marked Mandatory in code, the `BuildMandatoryIndices()` method in `MessageParser` will require it. A **terminating BSM** (using .V with 'X' source indicator and only .I element) will fail validation because .F is absent.

**Example that would fail:**
```
BSM
.V/1XPIT                  — Terminating bag at PIT
.I/US817/05DEC/FRA/J      — Inbound from FRA (no .F needed)
.N/5037155090005
.P/2PAGE/L/B
ENDBSM
```

### BUG 3 (Low): BUM parser includes elements not in BUM spec

**File:** `Parsers/Messages/BumParser.cs:23-24,29`

The BumParser includes three elements that are NOT in the BUM Element Sequence Summary (Section 6.5) or BUM Construction (Section 6.8):

| Element | In Code | In BUM Spec (Section 6.5) |
|---------|---------|---------------------------|
| .H | Optional (line 23) | NOT listed |
| .W | Optional (line 24) | NOT listed |
| .T | Optional (line 29) | NOT listed |

None of the BUM examples (6.9.1–6.9.5) use .H, .W, or .T.

**Note:** The Quick Reference table (Section 2.2) may show some of these as "O" for BUM, but the section-specific Element Sequence Summary is the definitive reference. This is a spec-compliance issue rather than a functional bug — these extra elements won't cause failures, but the parser will accept elements it shouldn't.

---

## 6. Minor Issues

### 6.1 Typo in Consts.cs

**File:** `Domain/Consts.cs:13`
```csharp
public const string BNS = "BNS"; // Baggage Not Seend Message
```
"Seend" should be "Seen".

### 6.2 BAM constant missing from Consts.cs

**File:** `Domain/Consts.cs`

The BCM secondary message types defined are: FCM, FMM, FOM, DBM.
**BAM** (Baggage Acknowledgement Message) is not defined. It would be needed for the BAM parser.

### 6.3 DependencyInjection does not register missing parsers

**File:** `Application/DependencyInjection.cs:58-69`

The message handler dictionary only maps:
- BSM, BPM, BSM+CHG, BSM+DEL, BUM
- BCM+FOM, BCM+FCM, BCM+DBM

Missing from registration: BTM, BTM+DEL, BNS, BCM+BAM, BCM+FMM, BMM, BRQ

### 6.4 End identifier consistency

The PDF specifies unique end identifiers per message: ENDBTM, ENDBSM, ENDBPM, ENDBUM, ENDBNS, ENDBCM (for all BCM sub-types), ENDBMM, ENDBRQ. The parser should validate the correct end identifier matches the message type.

---

## Appendix: Source Indicator Values

| Code | Meaning | Used In |
|------|---------|---------|
| L | Local (originating station) | BSM, BPM, BUM, BNS, BCM, BRQ |
| T | Transfer (connecting station) | BTM (always T), BSM, BPM, BUM, BNS, BCM, BMM |
| X | Terminating (final destination) | BSM |
| R | Remote check-in | BSM |

## Appendix: Exception Codes (.E element)

From RP 1745 Attachment A:

| Code | Description |
|------|-------------|
| AVIH | Animal in hold |
| BIKE | Bicycle |
| BULK | Bulky baggage |
| COUR | Commercial courier |
| CPY | Copy tag required/done |
| CPYA | Copy tag authorized |
| CPYD | Copy tag by DCS |
| CPYN | Copy tag not authorized |
| CREW | Crew member's baggage |
| DAA | Deliver at aircraft |
| DGR | Dangerous goods |
| DIPL | Diplomatic courier |
| DUPE | Duplicate tag number |
| FRAG | Fragile baggage |
| GRND | Ground transportation needed |
| GRP | Group baggage |
| HAJJ | Pilgrims to Mecca |
| HTLV | Hotel voucher (flight irregularity) |
| HVY | Heavy baggage |
| IROP | Irregular operation |
| JUMP | Passenger on jump seat |
| MIS | Mishandled baggage |
| PACK | Inadequate packaging |
| PBHA | Problem baggage handling area |
| PRIO | Priority baggage |
| RELD | Re-load |
| RRTE | Re-routed (tag not reissued) |
| RUSH | Unaccompanied/expedited |
| SCON | Short connection |
| SECU | Secured location |
| SPEQ | Sports equipment |
| STCK | Update routing on tag |
| TGRQ | Tag printing request |
| TOUR | Tour baggage |
| UNAC | Unaccompanied (involuntary re-route) |
| USEC | Unsecured location |
| VIP | Very important person |
| VFDB | Voluntary denied boarding |
| VOL | Insufficient volume |
| WCHR | Wheelchair checked through |
| WEAP | Weapons/firearms in checked bag |
| WGHT | Insufficient weight capacity |
| XBAG | Excess baggage |

## Appendix: Security Screening Codes (.X element)

**Instructions:** SEL (selected), NON (no screening), DEF (default)
**Results:** CLR (cleared), REJ (rejected), UCL (unclear)
**Reasons:** D (dark alarm), E (explosives), C (combined), N (no decision), T (timeout)
**Methods:** XRAY, AT (advanced tech), HAND (hand search), ETD (explosive trace), EBD (explosive bulk)

## Appendix: Baggage Irregularity Codes (.B element)

| Code | Description |
|------|-------------|
| NAL | Not authorized to load (loaded but should be offloaded) |
| OFF | Offloaded |
| UNS | Unseen (authorized but not loaded) |
| OND | On deck |
| ONA | On aircraft |
