-- =====================================================================================================================
-- ZMA sample data for the Flight module: rules, arrival and departure flights, two seasons with seasonal flights.
--
-- RUN IT IN : the ZMA tenant's Flight database, named  ZMA_AERO_FLIGHT  (tenant id + "_AERO_FLIGHT").
--             Connect with the role that owns the database (the migrator role), or any role that can INSERT and UPDATE
--             in the schemas ops and metadata. Run it by hand in pgAdmin (Query Tool) or:
--               psql -v ON_ERROR_STOP=1 -U <owner> -d ZMA_AERO_FLIGHT -f docs/deploy/zma-sample-data.sql
--             There is no tenant id column in the Flight database: the database IS the tenant, so nothing in the file
--             says "ZMA" except the home airport code ZMA (tenant setting FLIGHT.HomeAirport) used as the station.
--
-- EXPECTS   : The Flight migrations have run (schemas ops, metadata). The normal seeders have run too, but this file does
--             not depend on it: every reference row it needs (country types, countries, airports, airlines, aircraft
--             types, aircraft, terminals, stands, gates, counters, belts, statuses, delay reasons) is inserted only when
--             that code is missing, with the codes and values of the seed CSV files (src/Flight/Aero.Flight.Migrations/Seeds).
--             Rows that already exist are never changed.
--
-- TIME      : Every time is built in the airport's local time zone: the configuration Display.TimeZone (copied from the
--             tenant setting FLIGHT.TimeZone, ZMA = UTC), else UTC. That is the rule the Flight code uses for the flight
--             date (FlightDay): FlightDate = the local day of STA / STD. The anchor "T0" is the current hour; flights are
--             placed from -25 h to +26 h around it, so the data looks current when the file is run.
--
-- RE-RUNNING: Safe, and a second run changes nothing, also on another day: T0 is read back from the first sample arrival
--             (TK 9101) once it exists, so the data does not move. Every row is inserted only when its natural key is
--             missing: flights by flight number + flight date (arrival and departure each; airline code and estimated
--             date do not count, spaces and case do not count), rules by name, seasons by code, seasonal flights by
--             season + flight number, resources by flight + code, metadata by code. Everything runs in one transaction.
--             Sample flights carry the comment prefix "Sample data:"; the rows below flights (load, resources, delays)
--             are only ever added to flights with that prefix, so a real flight with the same number is left alone.
--
-- BILLING   : A billed flight (status INV, Invoiced) is final and locked, the application cannot change it any more, so NO
--             INV flight is created. The flights use these statuses only: SKD scheduled, LND landed, ONB on block (arrived),
--             DIV diverted, AIR airborne, CNL cancelled.
--
-- NOT DONE  : The file writes with plain SQL, so the application does not know about it: no outbox event is written
--             (FIDS and the Scanner are NOT told about these flights until something republishes them), no audit rows,
--             and the Rule Engine has not run on the flights. Rule actions only run when a flight is created or changed
--             through the API or an inbound message.
-- =====================================================================================================================

BEGIN;

-- ---------------------------------------------------------------------------------------------------------------------
-- 0. Settings used by the whole file (temporary, gone at COMMIT)
-- ---------------------------------------------------------------------------------------------------------------------
CREATE TEMP TABLE sample_cfg ON COMMIT DROP AS
SELECT
    -- The station time zone, as FlightDay resolves it: Display.TimeZone when it is a real zone, else UTC.
    z.tz,
    -- T0: the instant every offset below is counted from. Taken back from the sample arrival TK 9101 (its STA is T0 - 180 min)
    -- when it already exists, so a second run, on any day, computes the same times.
    COALESCE(
        (SELECT f."Sta" + interval '180 minutes'
           FROM ops."ArrivalFlight" f
          WHERE upper(replace(f."FlightNumber", ' ', '')) = 'TK9101' AND f."Comment" LIKE 'Sample data:%'
          ORDER BY f."Sta" LIMIT 1),
        date_trunc('hour', now())) AS t0
FROM (
    SELECT COALESCE(
        (SELECT c."Value" FROM ops."AeroConfiguration" c
          WHERE c."ConfigurationName" = 'Display.TimeZone'
            AND EXISTS (SELECT 1 FROM pg_timezone_names n WHERE n.name = c."Value")),
        'UTC') AS tz
) z;

-- ---------------------------------------------------------------------------------------------------------------------
-- 1. Reference data, only when the code is missing (the values of the seed CSV files)
-- ---------------------------------------------------------------------------------------------------------------------

-- Country types and countries (an airport's country type decides the flight's CountryType: D domestic, I international).
INSERT INTO metadata."CountryType" ("Code", "Description", "Severity") VALUES
    ('D', 'Domestic',      1),
    ('T', 'Transborder',  30),
    ('I', 'International', 60),
    ('A', 'All',          99)
ON CONFLICT ("Code") DO NOTHING;

INSERT INTO metadata."Country" ("Code", "Name", "CountryTypeCode", "CreatedAt", "CreatedBy") VALUES
    ('ZZ', 'ZETALAND',              'D', now(), 'sample-data'),
    ('TR', 'TURKIYE',               'I', now(), 'sample-data'),
    ('GB', 'UNITED KINGDOM',        'I', now(), 'sample-data'),
    ('DE', 'GERMANY',               'I', now(), 'sample-data'),
    ('NL', 'NETHERLANDS',           'I', now(), 'sample-data'),
    ('FR', 'FRANCE',                'I', now(), 'sample-data'),
    ('IT', 'ITALY',                 'I', now(), 'sample-data'),
    ('ES', 'SPAIN',                 'I', now(), 'sample-data'),
    ('AE', 'UNITED ARAB EMIRATES',  'I', now(), 'sample-data')
ON CONFLICT ("Code") DO NOTHING;

-- Airports: ZMA is the home airport (Zeta Metro Airport, UTC). ZMB is the other Zetaland airport, so a route to it is domestic.
INSERT INTO metadata."Airport" ("Code", "IataCode", "IcaoCode", "Name", "DisplayName", "CountryCode", "TimezoneCode", "CreatedAt", "CreatedBy") VALUES
    ('ZMA', 'ZMA', 'ZZMA', 'Zeta Metro Airport', 'Zeta Metro Airport', 'ZZ', 'UTC', now(), 'sample-data'),
    ('ZMB', 'ZMB', 'ZZMB', 'Zeta North',         'Zeta North',         'ZZ', 'UTC', now(), 'sample-data'),
    ('IST', 'IST', 'LTBA', 'Istanbul Atatürk',   'Istanbul Atatürk',   'TR', NULL,  now(), 'sample-data'),
    ('LHR', 'LHR', 'EGLL', 'Heathrow',           'Heathrow',           'GB', NULL,  now(), 'sample-data'),
    ('FRA', 'FRA', 'EDDF', 'Frankfurt',          'Frankfurt',          'DE', NULL,  now(), 'sample-data'),
    ('AMS', 'AMS', 'EHAM', 'Amsterdam',          'Amsterdam',          'NL', NULL,  now(), 'sample-data'),
    ('CDG', 'CDG', 'LFPG', 'Paris',              'Paris',              'FR', NULL,  now(), 'sample-data'),
    ('FCO', 'FCO', 'LIRF', 'Rome',               'Rome',               'IT', NULL,  now(), 'sample-data'),
    ('MAD', 'MAD', 'LEMD', 'Madrid',             'Madrid',             'ES', NULL,  now(), 'sample-data'),
    ('DXB', 'DXB', 'OMDB', 'Dubai',              'Dubai',              'AE', NULL,  now(), 'sample-data')
ON CONFLICT ("Code") DO NOTHING;

-- Airlines. The Code is the 3 letter code the flights use (airlineCode); the IATA code is the prefix of the flight number.
INSERT INTO metadata."Airline" ("Code", "IataCode", "IcaoCode", "Callsign", "Name", "DisplayName", "CountryCode", "CreatedAt", "CreatedBy") VALUES
    ('THY', 'TK', 'THY', NULL,       'TURKISH AIRLINES', 'TURKISH AIRLINES', 'TR', now(), 'sample-data'),
    ('BAW', 'BA', 'BAW', NULL,       'BRITISH AIRWAYS',  'BRITISH AIRWAYS',  'GB', now(), 'sample-data'),
    ('DLH', 'LH', 'DLH', 'LUFTHANSA','LUFTHANSA',        'LUFTHANSA',        'DE', now(), 'sample-data'),
    ('KLM', 'KL', 'KLM', 'KLM',      'KLM',              'KLM',              'NL', now(), 'sample-data'),
    ('AFR', 'AF', 'AFR', 'AIRFRANS', 'AIR FRANCE',       'AIR FRANCE',       'FR', now(), 'sample-data'),
    ('AZA', 'AZ', 'AZA', NULL,       'ALITALIA',         'ALITALIA Linee Aeree Italiane SpA', 'IT', now(), 'sample-data'),
    ('IBE', 'IB', 'IBE', 'IBERIA',   'IBERIA Lineas Aereas de Espana S', 'IBERIA Lineas Aereas de Espana S.A.', 'ES', now(), 'sample-data'),
    ('UAE', 'EK', 'UAE', 'EMIRATES', 'EMIRATES',         'EMIRATES',         'AE', now(), 'sample-data')
ON CONFLICT ("Code") DO NOTHING;

-- Aircraft types (size and noise category left empty: those lookup tables are not needed here).
INSERT INTO metadata."AircraftType" ("Code", "IataCode", "IcaoCode", "Manufacturer", "Model", "Mtow", "LandingWeight", "SeatCapacity", "IsBridgeRequired", "CreatedAt", "CreatedBy") VALUES
    ('A319', '319', 'A319', 'Airbus', 'Airbus A319',            75500,  66440, 144, true, now(), 'sample-data'),
    ('A320', '320', 'A320', 'Airbus', 'Airbus A320-200',        78000,  68640, 180, true, now(), 'sample-data'),
    ('A321', '321', 'A321', 'Airbus', 'Airbus A321-200',        93500,  82280, 220, true, now(), 'sample-data'),
    ('B734', '734', 'B734', 'Boeing', 'Boeing 737-400',         68040,  59880, 164, true, now(), 'sample-data'),
    ('B738', '738', 'B738', 'Boeing', 'Boeing 737-800',         79010,  69530, 189, true, now(), 'sample-data'),
    ('B789', '789', 'B789', 'Boeing', 'Boeing 787-9 Dreamliner', 254011, 223530, 290, true, now(), 'sample-data')
ON CONFLICT ("Code") DO NOTHING;

-- Aircraft registrations (fictional, the same ones the seed file has), each with its airline and type.
INSERT INTO metadata."Aircraft" ("Code", "AircraftTypeCode", "AirlineCode", "Owner", "Weight", "SeatCapacity", "CreatedAt", "CreatedBy") VALUES
    ('QXA641', 'A320', 'THY', 'TURKISH AIRLINES', 78000, 180, now(), 'sample-data'),
    ('QXA643', 'A319', 'THY', 'TURKISH AIRLINES', 75500, 144, now(), 'sample-data'),
    ('QXA123', 'B734', 'BAW', 'BRITISH AIRWAYS',  68040, 164, now(), 'sample-data'),
    ('QXA145', 'B738', 'DLH', 'LUFTHANSA',        79010, 189, now(), 'sample-data'),
    ('QXA147', 'B789', 'DLH', 'LUFTHANSA',       254011, 290, now(), 'sample-data'),
    ('QXA174', 'B738', 'KLM', 'KLM',              79010, 189, now(), 'sample-data'),
    ('QXA170', 'A319', 'AFR', 'AIR FRANCE',       75500, 144, now(), 'sample-data'),
    ('QXA236', 'A320', 'AZA', 'ALITALIA',         78000, 180, now(), 'sample-data'),
    ('QXA182', 'A321', 'IBE', 'IBERIA Lineas Aereas de Espana S', 93500, 220, now(), 'sample-data'),
    ('QXA291', 'B738', 'UAE', 'EMIRATES',         79010, 189, now(), 'sample-data')
ON CONFLICT ("Code") DO NOTHING;

-- Flight status and flight type. The status codes are the new set (SKD, EST, LND, ONB, OFB, AIR, COM, DIV, CNL, INV), inserted only
-- where missing, so this works before and after the migration that moves the flight statuses to the new codes. The old codes
-- (TMO, TD, OFF, XLD, OCC, BIL) are not touched here. The flights use SKD, LND, ONB, DIV, AIR and CNL; type J = scheduled passenger.
INSERT INTO metadata."FlightStatus" ("Code", "Name", "Description", "IsUpdatable") VALUES
    ('SKD', 'Scheduled',  'Scheduled (initial status)',          true),
    ('EST', 'Estimated',  'Estimated time given',                true),
    ('LND', 'Landed',     'Landed / touched down',               true),
    ('ONB', 'On block',   'Arrived / on block',                  true),
    ('OFB', 'Off block',  'Departed from the stand / off block', true),
    ('AIR', 'Airborne',   'Take off / airborne',                 true),
    ('COM', 'Completed',  'Completed flight',                    true),
    ('DIV', 'Diverted',   'Diverted from the operating airport', true),
    ('CNL', 'Cancelled',  'Ops cancelled',                       true),
    ('INV', 'Invoiced',   'Invoiced: final and locked',          false)
ON CONFLICT ("Code") DO NOTHING;

INSERT INTO metadata."FlightType" ("Code", "Description", "DisplayCode") VALUES
    ('J', 'Scheduled Passenger', 'P')
ON CONFLICT ("Code") DO NOTHING;

-- Terminals A (domestic) and B (international), stands P01..P09, gate type T.
INSERT INTO metadata."Terminal" ("Code", "Description", "CreatedAt", "CreatedBy") VALUES
    ('A', 'Domestic Terminal',      now(), 'sample-data'),
    ('B', 'International Terminal', now(), 'sample-data')
ON CONFLICT ("Code") DO NOTHING;

INSERT INTO metadata."ParkPositionType" ("Code", "Description") VALUES
    ('P', 'Parking')
ON CONFLICT ("Code") DO NOTHING;

INSERT INTO metadata."ParkPosition" ("Code", "TypeCode", "Capacity", "CreatedAt", "CreatedBy")
SELECT 'P0' || n, 'P', 1, now(), 'sample-data' FROM generate_series(1, 9) AS n
ON CONFLICT ("Code") DO NOTHING;

INSERT INTO metadata."GateType" ("Code", "Description") VALUES
    ('T', 'Terminal')
ON CONFLICT ("Code") DO NOTHING;

-- Gates, check-in counters and baggage belts of terminal B, with the statuses the sample resources use.
INSERT INTO metadata."Gate" ("Code", "GateTypeCode", "Description", "TerminalCode", "Capacity", "HasLoadingBridge", "HasPca", "CreatedAt", "CreatedBy") VALUES
    ('B01', 'T', 'Terminal B Bridge', 'B', 3, true, true, now(), 'sample-data'),
    ('B02', 'T', 'Terminal B Bridge', 'B', 3, true, true, now(), 'sample-data'),
    ('B03', 'T', 'Terminal B Bridge', 'B', 3, true, true, now(), 'sample-data'),
    ('B04', 'T', 'Terminal B Bridge', 'B', 3, true, true, now(), 'sample-data'),
    ('B05', 'T', 'Terminal B Bridge', 'B', 3, true, true, now(), 'sample-data')
ON CONFLICT ("Code") DO NOTHING;

INSERT INTO metadata."Counter" ("Code", "Description", "TerminalCode", "CreatedAt", "CreatedBy") VALUES
    ('17', 'Island 1', 'B', now(), 'sample-data'),
    ('18', 'Island 1', 'B', now(), 'sample-data'),
    ('19', 'Island 1', 'B', now(), 'sample-data'),
    ('20', 'Island 1', 'B', now(), 'sample-data')
ON CONFLICT ("Code") DO NOTHING;

INSERT INTO metadata."ArrivalBelt" ("Code", "Description", "Capacity", "TerminalCode", "CreatedAt", "CreatedBy") VALUES
    ('B1', 'Terminal B Belt 1', 4, 'B', now(), 'sample-data'),
    ('B2', 'Terminal B Belt 2', 4, 'B', now(), 'sample-data'),
    ('B3', 'Terminal B Belt 3', 4, 'B', now(), 'sample-data')
ON CONFLICT ("Code") DO NOTHING;

INSERT INTO metadata."GateStatus" ("Code", "Description", "IsDefault", "IsOpenValue", "IsCloseValue") VALUES
    ('S', 'Assigned', false, false, false),
    ('B', 'Boarding', false, false, false),
    ('C', 'Closed',   false, false, true)
ON CONFLICT ("Code") DO NOTHING;

INSERT INTO metadata."CounterStatus" ("Code", "Description", "IsDefault", "IsOpenValue", "IsCloseValue") VALUES
    ('S', 'Assigned', false, false, false),
    ('O', 'Occupied', false, true,  false),
    ('C', 'Closed',   false, false, true)
ON CONFLICT ("Code") DO NOTHING;

INSERT INTO metadata."ArrivalBeltStatus" ("Code", "Description", "IsDefault", "IsOpenValue", "IsCloseValue") VALUES
    ('S', 'Assigned',          false, true,  false),
    ('F', 'First Bag on Belt', false, false, false),
    ('C', 'Closed',            false, false, true)
ON CONFLICT ("Code") DO NOTHING;

-- Delay reasons the sample delays use (IATA delay codes): 71 weather at the departure station, 93V late arrival of the aircraft.
INSERT INTO metadata."DelayReason" ("Code", "AlphabeticCode", "Description", "CreatedAt", "CreatedBy") VALUES
    ('71',  'WO',  'Weather departure station',                   now(), 'sample-data'),
    ('93V', 'RAV', 'Late arrival due to weather at destination',  now(), 'sample-data')
ON CONFLICT ("Code") DO NOTHING;

-- ---------------------------------------------------------------------------------------------------------------------
-- 2. Arrival flights (10)
--    Times are minutes from T0 (the current hour), local to the station. Statuses: SKD scheduled, LND landed,
--    ONB on block, DIV diverted, CNL cancelled. previous_airport is the last stop before ZMA: the origin itself for a
--    direct flight, never blank. The pax / baggage columns fill the flight's load table (ops.ArrivalFlightLoadInfo).
-- ---------------------------------------------------------------------------------------------------------------------
CREATE TEMP TABLE sample_arrival (
    flight_number text, airline text, origin text, previous_airport text, aircraft_type text, registration text,
    terminal text, stand text, status text,
    sta int, eta int, touch_down int, ata int, on_block int,
    divert_airport text, cancelled int, comment text,
    pax1 int, pax2 int, pax3 int, pax_transit int, pax_assist int, crew int, cockpit int,
    baggage_kg numeric, baggage_pcs numeric, cargo_kg numeric, mail_kg numeric
) ON COMMIT DROP;

INSERT INTO sample_arrival VALUES
 -- on time / arrived
 ('TK 9101','THY','IST','IST','A320','QXA641','B','P01','ONB',  -180,-185,-187,-187,-176, NULL,NULL,'Sample data: arrived 5 min early, on block',
    150,14,4,   6,3, 6,2, 2150,190, 800,120),
 ('BA 9102','BAW','LHR','LHR','B734','QXA123','B','P02','LND',    -20, -12, -12,NULL,NULL, NULL,NULL,'Sample data: landed 8 min late, taxiing in',
    140,12,3,   0,2, 5,2, 1800,160, 300, 40),
 -- scheduled, on time and delayed
 ('LH 9103','DLH','FRA','FRA','B738','QXA145','B','P03','SKD',   45,  45,NULL,NULL,NULL, NULL,NULL,'Sample data: scheduled, on time',
    160,15,4,   8,1, 6,2, 2000,180, 500, 60),
 ('KL 9104','KLM','AMS','AMS','B738','QXA174','B','P04','SKD',   95, 140,NULL,NULL,NULL, NULL,NULL,'Sample data: delayed 45 min (weather at the origin)',
    155,10,2,   4,0, 6,2, 1900,170, 250, 30),
 -- a flight with a stop: DXB -> IST -> ZMA, so the previous airport (IST) differs from the origin (DXB)
 ('EK 9106','UAE','DXB','IST','B738','QXA291','B','P05','SKD',  150, 150,NULL,NULL,NULL, NULL,NULL,'Sample data: via IST, the previous airport differs from the origin',
    170,9,3,    22,4, 6,2, 2600,230, 1500,200),
 -- cancelled (CancellationDateTime is set, as the Cancel flow does)
 ('AZ 9107','AZA','FCO','FCO','A320','QXA236','B',NULL,'CNL',   210,NULL,NULL,NULL,NULL, NULL, -60,'Sample data: cancelled by the airline',
    NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL),
 -- diverted to the other Zetaland airport
 ('IB 9108','IBE','MAD','MAD','A321','QXA182','B',NULL,'DIV',   -60, -60,NULL,NULL,NULL, 'ZMB',NULL,'Sample data: diverted to ZMB because of weather',
    NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL),
 -- domestic (ZMB -> ZMA): country type D, terminal A
 ('TK 9109','THY','ZMB','ZMB','A319','QXA643','A','P06','SKD',  300, 300,NULL,NULL,NULL, NULL,NULL,'Sample data: domestic flight (country type D)',
    120,8,2,    0,2, 5,2, 1200,110, 100, 20),
 -- tomorrow and yesterday
 ('LH 9110','DLH','FRA','FRA','B789','QXA147','B','P07','SKD', 1500,1500,NULL,NULL,NULL, NULL,NULL,'Sample data: tomorrow, wide-body',
    240,20,6,   30,6, 10,3, 4600,410, 4200,350),
 ('BA 9111','BAW','LHR','LHR','B734','QXA123','B','P01','ONB', -1500,-1498,-1500,-1500,-1490, NULL,NULL,'Sample data: yesterday, completed',
    135,11,2,   3,1, 5,2, 1700,150, 260, 35);

-- The flights. FlightDate = the local day of STA. CountryType = the worst (highest severity) country type of the origin and
-- the previous airport, as the Flight code resolves it.
INSERT INTO ops."ArrivalFlight" (
    "AirlineCode", "FlightNumber", "FlightDate", "FlightTypeCode", "StatusCode", "CountryType",
    "AircraftCode", "AircraftTypeCode", "ParkPositionCode", "CurrentParkPositionCode", "TerminalCode",
    "Comment", "IsGeneralAviation", "CancellationDateTime",
    "Sta", "Eta", "Ata", "TouchDown", "OnBlock", "OriginAirportCode", "PreviousAirportCode", "DivertAirportCode", "IsDivertedFlight",
    "CreatedAt", "CreatedBy")
SELECT a.airline, a.flight_number, ((cfg.t0 + a.sta * interval '1 minute') AT TIME ZONE cfg.tz)::date, 'J', a.status,
       (SELECT ct."Code" FROM metadata."Airport" ap
          JOIN metadata."Country" co ON co."Code" = ap."CountryCode"
          JOIN metadata."CountryType" ct ON ct."Code" = co."CountryTypeCode"
         WHERE ap."Code" IN (a.origin, a.previous_airport)
         ORDER BY ct."Severity" DESC LIMIT 1),
       a.registration, a.aircraft_type, a.stand, CASE WHEN a.status IN ('LND', 'ONB') THEN a.stand END, a.terminal,
       a.comment, false, cfg.t0 + a.cancelled * interval '1 minute',
       cfg.t0 + a.sta * interval '1 minute',
       cfg.t0 + a.eta * interval '1 minute',
       cfg.t0 + a.ata * interval '1 minute',
       cfg.t0 + a.touch_down * interval '1 minute',
       cfg.t0 + a.on_block * interval '1 minute',
       a.origin, a.previous_airport, a.divert_airport, a.divert_airport IS NOT NULL,
       now(), 'sample-data'
FROM sample_arrival a CROSS JOIN sample_cfg cfg
WHERE NOT EXISTS (
    SELECT 1 FROM ops."ArrivalFlight" f
     WHERE upper(replace(f."FlightNumber", ' ', '')) = upper(replace(a.flight_number, ' ', ''))
       AND f."FlightDate" = ((cfg.t0 + a.sta * interval '1 minute') AT TIME ZONE cfg.tz)::date);

-- Passenger, crew and baggage figures (one load row per flight; PaxTotal = adults + children + infants).
INSERT INTO ops."ArrivalFlightLoadInfo" (
    "FlightId", "PaxTotal", "PaxTransit", "PaxAssistanceRequired", "Pax1", "Pax2", "Pax3", "CrewNumber", "CrewCockpit",
    "BaggageWeight", "BaggageTotal", "CargoWeight", "MailWeight")
SELECT f."Id", a.pax1 + a.pax2 + a.pax3, a.pax_transit, a.pax_assist, a.pax1, a.pax2, a.pax3, a.crew, a.cockpit,
       a.baggage_kg, a.baggage_pcs, a.cargo_kg, a.mail_kg
FROM sample_arrival a
JOIN ops."ArrivalFlight" f ON upper(replace(f."FlightNumber", ' ', '')) = upper(replace(a.flight_number, ' ', ''))
                          AND f."Comment" = a.comment
ON CONFLICT ("FlightId") DO NOTHING;

-- Flights without figures (cancelled, diverted) still get an empty load row, as the application creates one for every flight.
INSERT INTO ops."ArrivalFlightLoadInfo" ("FlightId")
SELECT f."Id"
FROM sample_arrival a
JOIN ops."ArrivalFlight" f ON upper(replace(f."FlightNumber", ' ', '')) = upper(replace(a.flight_number, ' ', ''))
                          AND f."Comment" = a.comment
WHERE a.pax1 IS NULL
ON CONFLICT ("FlightId") DO NOTHING;

-- Delays: an arrival delay reason and the minutes (a delayed ETA alone is not a delay row).
INSERT INTO ops."ArrivalDelay" ("Id", "FlightId", "DelayCode", "DelayMinutes", "Comment")
SELECT nextval('public."FlightResourceSequence"'), f."Id", d.code, d.minutes, d.note
FROM (VALUES ('KL 9104', '71', 45::numeric, 'Sample data: weather at Amsterdam')) AS d(flight_number, code, minutes, note)
JOIN ops."ArrivalFlight" f ON upper(replace(f."FlightNumber", ' ', '')) = upper(replace(d.flight_number, ' ', ''))
                          AND f."Comment" LIKE 'Sample data:%'
WHERE NOT EXISTS (SELECT 1 FROM ops."ArrivalDelay" x WHERE x."FlightId" = f."Id" AND x."DelayCode" = d.code);

-- Baggage belts of the arrivals (code, status, planned and actual window, last bag).
INSERT INTO ops."ArrivalBelt" ("Id", "FlightId", "Code", "StatusCode", "BeginPlan", "EndPlan", "BeginActual", "EndActual", "LastBag", "IsComplimentary")
SELECT nextval('public."FlightResourceSequence"'), f."Id", b.code, b.status,
       cfg.t0 + b.bp * interval '1 minute', cfg.t0 + b.ep * interval '1 minute',
       cfg.t0 + b.ba * interval '1 minute', cfg.t0 + b.ea * interval '1 minute', cfg.t0 + b.lb * interval '1 minute', false
FROM (VALUES
    ('TK 9101', 'B1', 'C', -180, -140, -172, -135, -138),    -- closed, last bag delivered
    ('BA 9102', 'B2', 'F',  -20,   20,   -3, NULL, NULL),    -- first bag on the belt
    ('LH 9103', 'B3', 'S',   45,   85, NULL, NULL, NULL)     -- assigned, not open yet
) AS b(flight_number, code, status, bp, ep, ba, ea, lb)
CROSS JOIN sample_cfg cfg
JOIN ops."ArrivalFlight" f ON upper(replace(f."FlightNumber", ' ', '')) = upper(replace(b.flight_number, ' ', ''))
                          AND f."Comment" LIKE 'Sample data:%'
WHERE NOT EXISTS (SELECT 1 FROM ops."ArrivalBelt" x WHERE x."FlightId" = f."Id" AND x."Code" = b.code);

-- ---------------------------------------------------------------------------------------------------------------------
-- 3. Departure flights (10)
--    next_airport is the next stop after ZMA: the destination itself for a direct flight, never blank. Boarding is
--    shown by the gate row (status B) of LH 9203; the flight itself stays SKD until it is off block.
-- ---------------------------------------------------------------------------------------------------------------------
CREATE TEMP TABLE sample_departure (
    flight_number text, airline text, destination text, next_airport text, aircraft_type text, registration text,
    terminal text, stand text, status text,
    std int, etd int, atd int, off_block int, take_off int, final_call int, cancelled int, comment text,
    pax1 int, pax2 int, pax3 int, pax_transit int, pax_assist int, crew int, cockpit int,
    baggage_kg numeric, baggage_pcs numeric, cargo_kg numeric, mail_kg numeric
) ON COMMIT DROP;

INSERT INTO sample_departure VALUES
 -- departed on time (AIR = airborne), the turnaround of arrival TK 9101
 ('TK 9201','THY','IST','IST','A320','QXA641','B','P01','AIR',  -30, -30, -34, -34, -22, -45, NULL,'Sample data: departed on time',
    148,13,4,   6,3, 6,2, 2100,188, 700,100),
 -- scheduled, on time: the turnaround of arrival BA 9102
 ('BA 9202','BAW','LHR','LHR','B734','QXA123','B','P02','SKD',   75,  75,NULL,NULL,NULL, 55, NULL,'Sample data: scheduled, on time',
    138,12,3,   0,2, 5,2, 1750,158, 280, 40),
 -- boarding now: the gate row has status B
 ('LH 9203','DLH','FRA','FRA','B738','QXA145','B','P08','SKD',   20,  20,NULL,NULL,NULL,  5, NULL,'Sample data: boarding',
    162,14,4,   7,1, 6,2, 2050,184, 520, 60),
 -- delayed 30 min by the late inbound aircraft of arrival KL 9104
 ('KL 9204','KLM','AMS','AMS','B738','QXA174','B','P04','SKD',  230, 260,NULL,NULL,NULL, NULL, NULL,'Sample data: delayed 30 min (late inbound aircraft)',
    150,10,2,   3,0, 6,2, 1850,165, 240, 30),
 -- check-in open
 ('AF 9205','AFR','CDG','CDG','A319','QXA170','B','P09','SKD',  120, 120,NULL,NULL,NULL, 100, NULL,'Sample data: check-in open',
    112,8,2,    2,1, 5,2, 1300,118, 150, 20),
 -- cancelled
 ('AZ 9206','AZA','FCO','FCO','A320','QXA236','B',NULL,'CNL',    45,NULL,NULL,NULL,NULL, NULL,  -30,'Sample data: cancelled by the airline',
    NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL),
 -- a flight with a stop: ZMA -> IST -> DXB, so the next airport (IST) differs from the final destination (DXB)
 ('EK 9207','UAE','DXB','IST','B738','QXA291','B','P05','SKD',  180, 180,NULL,NULL,NULL, NULL, NULL,'Sample data: via IST, the next airport differs from the final destination',
    165,8,3,    20,3, 6,2, 2500,220, 1400,180),
 -- tomorrow
 ('IB 9208','IBE','MAD','MAD','A321','QXA182','B',NULL,'SKD',  1560,1560,NULL,NULL,NULL, NULL, NULL,'Sample data: tomorrow',
    200,12,3,   5,2, 6,2, 2300,205, 900,100),
 -- domestic (ZMA -> ZMB): country type D, terminal A
 ('TK 9209','THY','ZMB','ZMB','A319','QXA643','A','P06','SKD',  360, 360,NULL,NULL,NULL, NULL, NULL,'Sample data: domestic flight (country type D)',
    118,6,2,    0,2, 5,2, 1100,100, 80,15),
 -- yesterday, departed
 ('BA 9210','BAW','LHR','LHR','B734','QXA123','B','P01','AIR', -1380,-1380,-1385,-1385,-1370, -1400, NULL,'Sample data: yesterday, departed',
    130,10,2,   2,1, 5,2, 1650,148, 250,30);

INSERT INTO ops."DepartureFlight" (
    "AirlineCode", "FlightNumber", "FlightDate", "FlightTypeCode", "StatusCode", "CountryType",
    "AircraftCode", "AircraftTypeCode", "ParkPositionCode", "CurrentParkPositionCode", "TerminalCode",
    "Comment", "IsGeneralAviation", "CancellationDateTime",
    "Std", "Etd", "Atd", "OffBlock", "TakeOff", "FinalCall", "DestinationAirportCode", "NextAirportCode",
    "CreatedAt", "CreatedBy")
SELECT d.airline, d.flight_number, ((cfg.t0 + d.std * interval '1 minute') AT TIME ZONE cfg.tz)::date, 'J', d.status,
       (SELECT ct."Code" FROM metadata."Airport" ap
          JOIN metadata."Country" co ON co."Code" = ap."CountryCode"
          JOIN metadata."CountryType" ct ON ct."Code" = co."CountryTypeCode"
         WHERE ap."Code" IN (d.destination, d.next_airport)
         ORDER BY ct."Severity" DESC LIMIT 1),
       d.registration, d.aircraft_type, d.stand, CASE WHEN d.status = 'AIR' THEN NULL ELSE d.stand END, d.terminal,
       d.comment, false, cfg.t0 + d.cancelled * interval '1 minute',
       cfg.t0 + d.std * interval '1 minute',
       cfg.t0 + d.etd * interval '1 minute',
       cfg.t0 + d.atd * interval '1 minute',
       cfg.t0 + d.off_block * interval '1 minute',
       cfg.t0 + d.take_off * interval '1 minute',
       cfg.t0 + d.final_call * interval '1 minute',
       d.destination, d.next_airport,
       now(), 'sample-data'
FROM sample_departure d CROSS JOIN sample_cfg cfg
WHERE NOT EXISTS (
    SELECT 1 FROM ops."DepartureFlight" f
     WHERE upper(replace(f."FlightNumber", ' ', '')) = upper(replace(d.flight_number, ' ', ''))
       AND f."FlightDate" = ((cfg.t0 + d.std * interval '1 minute') AT TIME ZONE cfg.tz)::date);

INSERT INTO ops."DepartureFlightLoadInfo" (
    "FlightId", "PaxTotal", "PaxTransit", "PaxAssistanceRequired", "Pax1", "Pax2", "Pax3", "CrewNumber", "CrewCockpit",
    "BaggageWeight", "BaggageTotal", "CargoWeight", "MailWeight")
SELECT f."Id", d.pax1 + d.pax2 + d.pax3, d.pax_transit, d.pax_assist, d.pax1, d.pax2, d.pax3, d.crew, d.cockpit,
       d.baggage_kg, d.baggage_pcs, d.cargo_kg, d.mail_kg
FROM sample_departure d
JOIN ops."DepartureFlight" f ON upper(replace(f."FlightNumber", ' ', '')) = upper(replace(d.flight_number, ' ', ''))
                            AND f."Comment" = d.comment
ON CONFLICT ("FlightId") DO NOTHING;

INSERT INTO ops."DepartureFlightLoadInfo" ("FlightId")
SELECT f."Id"
FROM sample_departure d
JOIN ops."DepartureFlight" f ON upper(replace(f."FlightNumber", ' ', '')) = upper(replace(d.flight_number, ' ', ''))
                            AND f."Comment" = d.comment
WHERE d.pax1 IS NULL
ON CONFLICT ("FlightId") DO NOTHING;

INSERT INTO ops."DepartureDelay" ("Id", "FlightId", "DelayCode", "DelayMinutes", "Comment")
SELECT nextval('public."FlightResourceSequence"'), f."Id", d.code, d.minutes, d.note
FROM (VALUES ('KL 9204', '93V', 30::numeric, 'Sample data: late inbound aircraft KL 9104')) AS d(flight_number, code, minutes, note)
JOIN ops."DepartureFlight" f ON upper(replace(f."FlightNumber", ' ', '')) = upper(replace(d.flight_number, ' ', ''))
                            AND f."Comment" LIKE 'Sample data:%'
WHERE NOT EXISTS (SELECT 1 FROM ops."DepartureDelay" x WHERE x."FlightId" = f."Id" AND x."DelayCode" = d.code);

-- Gates: closed after departure, boarding now (B), assigned for later flights. BoardingPlan / BoardingActual are the boarding times.
INSERT INTO ops."DepartureGate" ("Id", "FlightId", "Code", "StatusCode", "BeginPlan", "EndPlan", "BeginActual", "EndActual", "BoardingPlan", "BoardingActual", "IsComplimentary")
SELECT nextval('public."FlightResourceSequence"'), f."Id", g.code, g.status,
       cfg.t0 + g.bp * interval '1 minute', cfg.t0 + g.ep * interval '1 minute',
       cfg.t0 + g.ba * interval '1 minute', cfg.t0 + g.ea * interval '1 minute',
       cfg.t0 + g.bop * interval '1 minute', cfg.t0 + g.boa * interval '1 minute', false
FROM (VALUES
    ('TK 9201', 'B01', 'C',  -90, -35,  -88, -36,  -70, -69),   -- closed, flight gone
    ('LH 9203', 'B02', 'B',  -40,  15,  -38, NULL, -15, -14),   -- boarding now
    ('BA 9202', 'B04', 'S',   15,  70, NULL, NULL,  40, NULL),  -- assigned
    ('AF 9205', 'B03', 'S',   60, 115, NULL, NULL,  85, NULL),
    ('EK 9207', 'B05', 'S',  120, 175, NULL, NULL, 145, NULL)
) AS g(flight_number, code, status, bp, ep, ba, ea, bop, boa)
CROSS JOIN sample_cfg cfg
JOIN ops."DepartureFlight" f ON upper(replace(f."FlightNumber", ' ', '')) = upper(replace(g.flight_number, ' ', ''))
                            AND f."Comment" LIKE 'Sample data:%'
WHERE NOT EXISTS (SELECT 1 FROM ops."DepartureGate" x WHERE x."FlightId" = f."Id" AND x."Code" = g.code);

-- Check-in counters: closed, open (O), assigned (S).
INSERT INTO ops."DepartureCounter" ("Id", "FlightId", "Code", "StatusCode", "BeginPlan", "EndPlan", "BeginActual", "EndActual", "IsComplimentary")
SELECT nextval('public."FlightResourceSequence"'), f."Id", c.code, c.status,
       cfg.t0 + c.bp * interval '1 minute', cfg.t0 + c.ep * interval '1 minute',
       cfg.t0 + c.ba * interval '1 minute', cfg.t0 + c.ea * interval '1 minute', false
FROM (VALUES
    ('TK 9201', '17', 'C', -180,  -70, -178, -72),    -- closed
    ('LH 9203', '18', 'C', -130,  -20, -128, -22),    -- closed, flight boarding
    ('AF 9205', '19', 'O',  -30,   80,  -29, NULL),   -- open now
    ('BA 9202', '20', 'S',  -75,   35, NULL, NULL)    -- assigned, opens soon
) AS c(flight_number, code, status, bp, ep, ba, ea)
CROSS JOIN sample_cfg cfg
JOIN ops."DepartureFlight" f ON upper(replace(f."FlightNumber", ' ', '')) = upper(replace(c.flight_number, ' ', ''))
                            AND f."Comment" LIKE 'Sample data:%'
WHERE NOT EXISTS (SELECT 1 FROM ops."DepartureCounter" x WHERE x."FlightId" = f."Id" AND x."Code" = c.code);

-- ---------------------------------------------------------------------------------------------------------------------
-- 4. Turnaround links (arrival <-> departure of the same aircraft), only filled while still empty
-- ---------------------------------------------------------------------------------------------------------------------
UPDATE ops."ArrivalFlight" a
   SET "DepartureFlightId" = d."Id"
  FROM (VALUES ('TK 9101', 'TK 9201'), ('BA 9102', 'BA 9202'), ('KL 9104', 'KL 9204')) AS l(arrival_number, departure_number)
  JOIN ops."DepartureFlight" d ON upper(replace(d."FlightNumber", ' ', '')) = upper(replace(l.departure_number, ' ', ''))
                              AND d."Comment" LIKE 'Sample data:%'
 WHERE upper(replace(a."FlightNumber", ' ', '')) = upper(replace(l.arrival_number, ' ', ''))
   AND a."Comment" LIKE 'Sample data:%'
   AND a."DepartureFlightId" IS NULL;

UPDATE ops."DepartureFlight" d
   SET "ArrivalFlightId" = a."Id"
  FROM (VALUES ('TK 9101', 'TK 9201'), ('BA 9102', 'BA 9202'), ('KL 9104', 'KL 9204')) AS l(arrival_number, departure_number)
  JOIN ops."ArrivalFlight" a ON upper(replace(a."FlightNumber", ' ', '')) = upper(replace(l.arrival_number, ' ', ''))
                            AND a."Comment" LIKE 'Sample data:%'
 WHERE upper(replace(d."FlightNumber", ' ', '')) = upper(replace(l.departure_number, ' ', ''))
   AND d."Comment" LIKE 'Sample data:%'
   AND d."ArrivalFlightId" IS NULL;

-- ---------------------------------------------------------------------------------------------------------------------
-- 5. Seasons and seasonal flights (the schedule)
--    A season (ops.ScheduleSeason) is a named date range. A seasonal flight is a template inside a season: a flight number
--    that operates on given weekdays (OpsDays, 7 characters, position n holds the digit n when the flight operates on ISO
--    weekday n, a dot when it does not: "1234567" daily, "1.3.5.7" Mon Wed Fri Sun) between PeriodBegin and PeriodEnd, at
--    the time of day of STA / STD. The job SeasonalFlightScheduleProcessorJob reads these every day and creates the next
--    day's real arrival and departure flights from the ones whose season and period cover that day. The seasonal flight
--    numbers below (98xx) differ from the sample flights above, so the job adds flights next to them.
--    Two seasons: SAMPLE-CURRENT (running now, 30 days back to 120 days ahead) and SAMPLE-NEXT (starts the day after
--    SAMPLE-CURRENT ends, 90 days long). Dates are local midnight, like the web page stores them.
-- ---------------------------------------------------------------------------------------------------------------------
INSERT INTO ops."ScheduleSeason" ("Id", "Description", "BeginDate", "EndDate", "CreatedAt", "CreatedBy")
SELECT s.code, s.description,
       ((cfg.t0 AT TIME ZONE cfg.tz)::date + s.begin_offset) AT TIME ZONE cfg.tz,
       ((cfg.t0 AT TIME ZONE cfg.tz)::date + s.end_offset)   AT TIME ZONE cfg.tz,
       now(), 'sample-data'
FROM (VALUES
    ('SAMPLE-CURRENT', 'Sample season: running now',                                  -30, 120),
    ('SAMPLE-NEXT',    'Sample season: starts the day after the current one ends',    121, 211)
) AS s(code, description, begin_offset, end_offset)
CROSS JOIN sample_cfg cfg
ON CONFLICT ("Id") DO NOTHING;

-- Seasonal arrivals. The STA is the first day of the period plus the local time of day.
CREATE TEMP TABLE sample_season_arrival (
    season text, airline text, flight_number text, origin text, previous_airport text, aircraft_type text,
    ops_days text, local_time time, over_midnight boolean, comment text
) ON COMMIT DROP;
INSERT INTO sample_season_arrival VALUES
    ('SAMPLE-CURRENT', 'THY', 'TK 9801', 'IST', 'IST', 'A320', '1234567', '06:40', false, 'Sample data: daily from Istanbul'),
    ('SAMPLE-CURRENT', 'BAW', 'BA 9811', 'LHR', 'LHR', 'B734', '1.3.5.7', '14:25', false, 'Sample data: Mon Wed Fri Sun from London'),
    ('SAMPLE-NEXT',    'DLH', 'LH 9821', 'FRA', 'FRA', 'B738', '12345..', '09:15', false, 'Sample data: weekdays from Frankfurt'),
    ('SAMPLE-NEXT',    'KLM', 'KL 9831', 'AMS', 'AMS', 'B738', '...4..7', '22:30', true,  'Sample data: Thu and Sun from Amsterdam, STA late in the evening, crosses midnight');

INSERT INTO ops."SeasonalFlightScheduleArrivalFlight" (
    "ScheduleSeasonCode", "AirlineCode", "FlightNumber", "CountryType", "AircraftTypeCode", "OpsDays", "Frequency",
    "IsOverMidnight", "IsTransit", "Comment", "Sta", "PeriodBegin", "PeriodEnd", "OriginAirportCode", "PreviousAirportCode",
    "CreatedAt", "CreatedBy")
SELECT a.season, a.airline, a.flight_number,
       (SELECT ct."Code" FROM metadata."Airport" ap
          JOIN metadata."Country" co ON co."Code" = ap."CountryCode"
          JOIN metadata."CountryType" ct ON ct."Code" = co."CountryTypeCode"
         WHERE ap."Code" IN (a.origin, a.previous_airport)
         ORDER BY ct."Severity" DESC LIMIT 1),
       a.aircraft_type, a.ops_days, 0, a.over_midnight, false, a.comment,
       ((s."BeginDate" AT TIME ZONE cfg.tz)::date + a.local_time) AT TIME ZONE cfg.tz,
       s."BeginDate", s."EndDate", a.origin, a.previous_airport, now(), 'sample-data'
FROM sample_season_arrival a
CROSS JOIN sample_cfg cfg
JOIN ops."ScheduleSeason" s ON s."Id" = a.season
WHERE NOT EXISTS (SELECT 1 FROM ops."SeasonalFlightScheduleArrivalFlight" x
                   WHERE x."ScheduleSeasonCode" = a.season
                     AND upper(replace(x."FlightNumber", ' ', '')) = upper(replace(a.flight_number, ' ', '')));

-- Seasonal departures.
CREATE TEMP TABLE sample_season_departure (
    season text, airline text, flight_number text, destination text, next_airport text, aircraft_type text,
    ops_days text, local_time time, over_midnight boolean, comment text
) ON COMMIT DROP;
INSERT INTO sample_season_departure VALUES
    ('SAMPLE-CURRENT', 'THY', 'TK 9802', 'IST', 'IST', 'A320', '1234567', '08:10', false, 'Sample data: daily to Istanbul'),
    ('SAMPLE-CURRENT', 'BAW', 'BA 9812', 'LHR', 'LHR', 'B734', '1.3.5.7', '16:00', false, 'Sample data: Mon Wed Fri Sun to London'),
    ('SAMPLE-NEXT',    'DLH', 'LH 9822', 'FRA', 'FRA', 'B738', '12345..', '10:45', false, 'Sample data: weekdays to Frankfurt'),
    ('SAMPLE-NEXT',    'KLM', 'KL 9832', 'AMS', 'AMS', 'B738', '...4..7', '23:40', true,  'Sample data: Thu and Sun to Amsterdam, STD late in the evening, crosses midnight');

INSERT INTO ops."SeasonalFlightScheduleDepartureFlight" (
    "ScheduleSeasonCode", "AirlineCode", "FlightNumber", "CountryType", "AircraftTypeCode", "OpsDays", "Frequency",
    "IsOverMidnight", "IsTransit", "Comment", "Std", "PeriodBegin", "PeriodEnd", "DestinationAirportCode", "NextAirportCode",
    "CreatedAt", "CreatedBy")
SELECT d.season, d.airline, d.flight_number,
       (SELECT ct."Code" FROM metadata."Airport" ap
          JOIN metadata."Country" co ON co."Code" = ap."CountryCode"
          JOIN metadata."CountryType" ct ON ct."Code" = co."CountryTypeCode"
         WHERE ap."Code" IN (d.destination, d.next_airport)
         ORDER BY ct."Severity" DESC LIMIT 1),
       d.aircraft_type, d.ops_days, 0, d.over_midnight, false, d.comment,
       ((s."BeginDate" AT TIME ZONE cfg.tz)::date + d.local_time) AT TIME ZONE cfg.tz,
       s."BeginDate", s."EndDate", d.destination, d.next_airport, now(), 'sample-data'
FROM sample_season_departure d
CROSS JOIN sample_cfg cfg
JOIN ops."ScheduleSeason" s ON s."Id" = d.season
WHERE NOT EXISTS (SELECT 1 FROM ops."SeasonalFlightScheduleDepartureFlight" x
                   WHERE x."ScheduleSeasonCode" = d.season
                     AND upper(replace(x."FlightNumber", ' ', '')) = upper(replace(d.flight_number, ' ', '')));

-- Link each seasonal arrival to the departure of the same aircraft (the same season), only while the link is empty.
UPDATE ops."SeasonalFlightScheduleArrivalFlight" a
   SET "LinkedDepartureFlightId" = d."Id"
  FROM ops."SeasonalFlightScheduleDepartureFlight" d
 WHERE a."LinkedDepartureFlightId" IS NULL AND a."Comment" LIKE 'Sample data:%' AND d."Comment" LIKE 'Sample data:%'
   AND a."ScheduleSeasonCode" = d."ScheduleSeasonCode"
   AND a."AirlineCode" = d."AirlineCode";

UPDATE ops."SeasonalFlightScheduleDepartureFlight" d
   SET "LinkedArrivalFlightId" = a."Id"
  FROM ops."SeasonalFlightScheduleArrivalFlight" a
 WHERE d."LinkedArrivalFlightId" IS NULL AND a."Comment" LIKE 'Sample data:%' AND d."Comment" LIKE 'Sample data:%'
   AND a."ScheduleSeasonCode" = d."ScheduleSeasonCode"
   AND a."AirlineCode" = d."AirlineCode";

-- ---------------------------------------------------------------------------------------------------------------------
-- 6. Business rules
--    A rule (ops.Rule) is evaluated by the Rule Engine when a flight is created, updated or deleted (its triggers):
--      * condition groups: the conditions of a group are joined by the group's operator (And: all, Or: any); the groups
--        of a rule are always ANDed together;
--      * actions run when the rule matches: SetField, AppendField, RequireResourceCount (top up N placeholder gates /
--        belts / counters), Finance (assign a payer), RaiseError (block the save with a message);
--      * StopOnMatch stops the rules after this one when it matches. A disabled rule is never evaluated.
--    Fields and triggers are the ones of the rule catalog (tables metadata."RuleField" and metadata."RuleTriggerOption").
--    These rules are inserted as a whole, only when no rule of that name exists, so a rule you edit or delete later is
--    never put back by a re-run. The rule that can block saves is created DISABLED: switch it on in the Rules page.
-- ---------------------------------------------------------------------------------------------------------------------
CREATE TEMP TABLE sample_rule      (name text, description text, enabled boolean, stop_on_match boolean) ON COMMIT DROP;
CREATE TEMP TABLE sample_rule_trig (name text, trigger text) ON COMMIT DROP;
CREATE TEMP TABLE sample_rule_grp  (name text, ord int, op text) ON COMMIT DROP;
CREATE TEMP TABLE sample_rule_cond (name text, grp int, field text, op text, value text) ON COMMIT DROP;
CREATE TEMP TABLE sample_rule_act  (name text, type text, target text, value text, match_value text, ord int) ON COMMIT DROP;

INSERT INTO sample_rule VALUES
    ('Sample: Narrow-body departure resources',  'Aircraft type starts with A32 or B73: 2 check-in counters, 1 gate and 1 belt',  true,  false),
    ('Sample: Wide-body arrival resources',      'Aircraft type starts with B74, B77, B78, A33 or A38: 2 gates and 2 belts',      true,  false),
    ('Sample: International flights use terminal B', 'Country type I: terminal B',                                                  true,  false),
    ('Sample: Domestic flights use terminal A',  'Country type D: terminal A',                                                    true,  false),
    ('Sample: General aviation flag',            'Flight type D (general / business aviation): mark the flight as general aviation', true, false),
    ('Sample: Block take-off without a gate',    'A departure cannot be set to AIR (airborne) while it has no gate. Created disabled: it blocks saves.', false, false);

INSERT INTO sample_rule_trig VALUES
    ('Sample: Narrow-body departure resources', 'DepartureCreated'),
    ('Sample: Wide-body arrival resources',     'ArrivalCreated'),
    ('Sample: International flights use terminal B', 'FlightCreated'),
    ('Sample: Domestic flights use terminal A', 'FlightCreated'),
    ('Sample: General aviation flag',           'FlightCreated'),
    ('Sample: General aviation flag',           'FlightUpdated'),
    ('Sample: Block take-off without a gate',   'DepartureUpdated');

INSERT INTO sample_rule_grp VALUES
    ('Sample: Narrow-body departure resources', 0, 'Or'),
    ('Sample: Wide-body arrival resources',     0, 'Or'),
    ('Sample: International flights use terminal B', 0, 'And'),
    ('Sample: Domestic flights use terminal A', 0, 'And'),
    ('Sample: General aviation flag',           0, 'And'),
    ('Sample: Block take-off without a gate',   0, 'And');

INSERT INTO sample_rule_cond VALUES
    ('Sample: Narrow-body departure resources', 0, 'AircraftTypeCode', 'StartsWith', 'A32'),
    ('Sample: Narrow-body departure resources', 0, 'AircraftTypeCode', 'StartsWith', 'B73'),
    ('Sample: Wide-body arrival resources',     0, 'AircraftTypeCode', 'StartsWith', 'B74'),
    ('Sample: Wide-body arrival resources',     0, 'AircraftTypeCode', 'StartsWith', 'B77'),
    ('Sample: Wide-body arrival resources',     0, 'AircraftTypeCode', 'StartsWith', 'B78'),
    ('Sample: Wide-body arrival resources',     0, 'AircraftTypeCode', 'StartsWith', 'A33'),
    ('Sample: Wide-body arrival resources',     0, 'AircraftTypeCode', 'StartsWith', 'A38'),
    ('Sample: International flights use terminal B', 0, 'CountryType',     'Equals',  'I'),
    ('Sample: Domestic flights use terminal A', 0, 'CountryType',     'Equals',     'D'),
    ('Sample: General aviation flag',           0, 'FlightTypeCode',  'Equals',     'D'),
    ('Sample: Block take-off without a gate',   0, 'Status',          'Equals',     'AIR'),
    ('Sample: Block take-off without a gate',   0, 'Gates',           'IsNull',     NULL);

INSERT INTO sample_rule_act VALUES
    ('Sample: Narrow-body departure resources', 'RequireResourceCount', 'RequiredCounters', '2', NULL, 0),
    ('Sample: Narrow-body departure resources', 'RequireResourceCount', 'RequiredGates',    '1', NULL, 1),
    ('Sample: Narrow-body departure resources', 'RequireResourceCount', 'RequiredBelts',    '1', NULL, 2),
    ('Sample: Wide-body arrival resources',     'RequireResourceCount', 'RequiredGates',    '2', NULL, 0),
    ('Sample: Wide-body arrival resources',     'RequireResourceCount', 'RequiredBelts',    '2', NULL, 1),
    ('Sample: International flights use terminal B', 'SetField',        'TerminalCode',     'B', NULL, 0),
    ('Sample: Domestic flights use terminal A', 'SetField',             'TerminalCode',     'A', NULL, 0),
    ('Sample: General aviation flag',           'SetField',             'IsGeneralAviation','true', NULL, 0),
    ('Sample: Block take-off without a gate',   'RaiseError',           'ValidationError',  'A departure cannot be set to taken off while it has no gate assigned.', NULL, 0);

-- One statement: a rule that is new brings its triggers, groups, conditions and actions along; a rule that exists is skipped whole.
WITH new_rule AS (
    INSERT INTO ops."Rule" ("Name", "Description", "IsEnabled", "StopOnMatch", "CreatedAt", "CreatedBy")
    SELECT r.name, r.description, r.enabled, r.stop_on_match, now(), 'sample-data'
      FROM sample_rule r
     WHERE NOT EXISTS (SELECT 1 FROM ops."Rule" x WHERE x."Name" = r.name)
    RETURNING "Id", "Name"
), new_trigger AS (
    INSERT INTO ops."RuleTrigger" ("RuleId", "Trigger")
    SELECT n."Id", t.trigger FROM sample_rule_trig t JOIN new_rule n ON n."Name" = t.name
    RETURNING 1
), new_action AS (
    INSERT INTO ops."RuleAction" ("RuleId", "ActionType", "TargetField", "Value", "MatchValue", "Order")
    SELECT n."Id", a.type, a.target, a.value, a.match_value, a.ord FROM sample_rule_act a JOIN new_rule n ON n."Name" = a.name
    RETURNING 1
), new_group AS (
    INSERT INTO ops."RuleConditionGroup" ("RuleId", "Order", "Operator")
    SELECT n."Id", g.ord, g.op FROM sample_rule_grp g JOIN new_rule n ON n."Name" = g.name
    RETURNING "Id", "RuleId", "Order"
)
INSERT INTO ops."RuleCondition" ("GroupId", "Field", "Operator", "Value")
SELECT ng."Id", c.field, c.op, c.value
  FROM sample_rule_cond c
  JOIN new_rule n   ON n."Name" = c.name
  JOIN new_group ng ON ng."RuleId" = n."Id" AND ng."Order" = c.grp;

COMMIT;

-- ---------------------------------------------------------------------------------------------------------------------
-- Check (optional): what the sample data holds. Run after the COMMIT.
-- ---------------------------------------------------------------------------------------------------------------------
-- SELECT 'ArrivalFlight' t, count(*) FROM ops."ArrivalFlight" WHERE "Comment" LIKE 'Sample data:%'
-- UNION ALL SELECT 'DepartureFlight', count(*) FROM ops."DepartureFlight" WHERE "Comment" LIKE 'Sample data:%'
-- UNION ALL SELECT 'ScheduleSeason', count(*) FROM ops."ScheduleSeason" WHERE "Id" LIKE 'SAMPLE-%'
-- UNION ALL SELECT 'SeasonalArrival', count(*) FROM ops."SeasonalFlightScheduleArrivalFlight" WHERE "Comment" LIKE 'Sample data:%'
-- UNION ALL SELECT 'SeasonalDeparture', count(*) FROM ops."SeasonalFlightScheduleDepartureFlight" WHERE "Comment" LIKE 'Sample data:%'
-- UNION ALL SELECT 'Rule', count(*) FROM ops."Rule" WHERE "Name" LIKE 'Sample:%';
