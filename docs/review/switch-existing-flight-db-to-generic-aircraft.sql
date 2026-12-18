-- Switch an EXISTING Aero Flight tenant database to the generic aircraft, aircraft types and airlines.
--
-- Generated from src/Flight/Aero.Flight.Migrations/Seeds (aircraft_types.csv, airlines.csv). NOT run by anything;
-- review it, take a backup, and run it by hand against one tenant database at a time (psql -1 -f this-file).
--
-- Order of work (see docs/review/metadata-review.md, section "Existing databases"):
--   1. Deploy the build with the new seeds and run Aero.Flight.Migrations once. Seeding only ADDS missing rows, so this
--      adds the fictional QX aircraft, the missing aircraft types and airlines, and leaves every old row in place.
--   2. Run this script. It needs those QX aircraft to exist and stops with an error if they do not.
--
-- What it does, in one transaction:
--   a. Overwrites the rows of the 107 generic aircraft types that an old database already holds under the same code
--      (the seeder never updates existing rows, so values such as Mtow or Model are still the old ones).
--   b. Points every flight that uses an old aircraft or type at a fictional QX aircraft of the matching generic type
--      (same type code, or the type whose code equals the old type's ICAO code); flights whose type has no match lose
--      the aircraft and the type (both columns are optional). The route, times and resources of a flight do not change.
--      The seasonal schedule flights get the same type mapping (they have no foreign key).
--   c. Deletes every old aircraft (anything that is not a QX registration), then every old aircraft type that is not
--      one of the 107, then every airline that is not one of the 928 kept ones and that nothing references.
--      An airline that a flight, code share, seasonal schedule flight, aircraft or child airline still uses is KEPT
--      and is listed by the last query, so you can decide about it.
--
-- Airline contacts and logos of a deleted airline go with it (ON DELETE CASCADE). The *Audit tables keep their history.

BEGIN;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM metadata."Aircraft" WHERE "Code" LIKE 'QX%') THEN
        RAISE EXCEPTION 'No QX aircraft found: run Aero.Flight.Migrations with the new seeds first.';
    END IF;
END
$$;

CREATE TEMP TABLE new_type (
    code citext PRIMARY KEY, iata text, icao text, size_category text, noise_category text, manufacturer text, model text,
    mtow numeric, landing_weight numeric, seat_capacity int, is_bridge_required boolean) ON COMMIT DROP;

INSERT INTO new_type VALUES
  ('A318', '318', 'A318', 'B', '4', 'Airbus', 'Airbus A318', 68000, 59840, 107, true),
  ('A319', '319', 'A319', 'C', '4', 'Airbus', 'Airbus A319', 75500, 66440, 144, true),
  ('A320', '320', 'A320', 'C', '4', 'Airbus', 'Airbus A320-200', 78000, 68640, 180, true),
  ('A321', '321', 'A321', 'C', '4', 'Airbus', 'Airbus A321-200', 93500, 82280, 220, true),
  ('A19N', '31N', 'A19N', 'C', '4', 'Airbus', 'Airbus A319neo', 75900, 66790, 144, true),
  ('A20N', '32N', 'A20N', 'C', '4', 'Airbus', 'Airbus A320neo', 79000, 69520, 186, true),
  ('A21N', '32Q', 'A21N', 'C', '4', 'Airbus', 'Airbus A321neo', 97000, 85360, 240, true),
  ('B712', '717', 'B712', 'B', '4', 'Boeing', 'Boeing 717-200', 54900, 48310, 117, true),
  ('B733', '733', 'B733', 'B', '3', 'Boeing', 'Boeing 737-300', 62820, 55280, 140, true),
  ('B734', '734', 'B734', 'B', '3', 'Boeing', 'Boeing 737-400', 68040, 59880, 164, true),
  ('B736', '736', 'B736', 'B', '4', 'Boeing', 'Boeing 737-600', 65090, 57280, 110, true),
  ('B737', '73G', 'B737', 'B', '4', 'Boeing', 'Boeing 737-700', 70080, 61670, 140, true),
  ('B738', '738', 'B738', 'C', '4', 'Boeing', 'Boeing 737-800', 79010, 69530, 189, true),
  ('B739', '739', 'B739', 'C', '4', 'Boeing', 'Boeing 737-900', 85130, 74910, 180, true),
  ('B37M', '7M7', 'B37M', 'C', '4', 'Boeing', 'Boeing 737 MAX 7', 80290, 70660, 172, true),
  ('B38M', '7M8', 'B38M', 'C', '4', 'Boeing', 'Boeing 737 MAX 8', 82190, 72330, 189, true),
  ('B39M', '7M9', 'B39M', 'C', '4', 'Boeing', 'Boeing 737 MAX 9', 88310, 77710, 220, true),
  ('B752', '752', 'B752', 'D', '4', 'Boeing', 'Boeing 757-200', 115660, 101780, 200, true),
  ('B753', '753', 'B753', 'D', '4', 'Boeing', 'Boeing 757-300', 122470, 107770, 243, true),
  ('MD82', 'M82', 'MD82', 'B', '3', 'McDonnell Douglas', 'McDonnell Douglas MD-82', 67810, 59670, 155, true),
  ('MD88', 'M88', 'MD88', 'B', '3', 'McDonnell Douglas', 'McDonnell Douglas MD-88', 67810, 59670, 150, true),
  ('MD90', 'M90', 'MD90', 'B', '4', 'McDonnell Douglas', 'McDonnell Douglas MD-90', 70760, 62270, 160, true),
  ('BCS1', '221', 'BCS1', 'B', '4', 'Airbus', 'Airbus A220-100', 60800, 53500, 120, true),
  ('BCS3', '223', 'BCS3', 'B', '4', 'Airbus', 'Airbus A220-300', 70900, 62390, 145, true),
  ('E170', 'E70', 'E170', 'A', '4', 'Embraer', 'Embraer 170', 37200, 32740, 76, true),
  ('E175', 'E75', 'E75L', 'A', '4', 'Embraer', 'Embraer 175', 38790, 34140, 78, true),
  ('E190', 'E90', 'E190', 'B', '4', 'Embraer', 'Embraer 190', 51800, 45580, 100, true),
  ('E195', 'E95', 'E195', 'B', '4', 'Embraer', 'Embraer 195', 52290, 46020, 116, true),
  ('E290', '290', 'E290', 'B', '4', 'Embraer', 'Embraer E190-E2', 56400, 49630, 106, true),
  ('E295', '295', 'E295', 'B', '4', 'Embraer', 'Embraer E195-E2', 61500, 54120, 132, true),
  ('CRJ2', 'CR2', 'CRJ2', 'A', '4', 'Bombardier', 'Bombardier CRJ-200', 23000, 20240, 50, false),
  ('CRJ7', 'CR7', 'CRJ7', 'A', '4', 'Bombardier', 'Bombardier CRJ-700', 34000, 29920, 70, true),
  ('CRJ9', 'CR9', 'CRJ9', 'A', '4', 'Bombardier', 'Bombardier CRJ-900', 38330, 33730, 90, true),
  ('CRJX', 'CRK', 'CRJX', 'A', '4', 'Bombardier', 'Bombardier CRJ-1000', 41640, 36640, 100, true),
  ('F100', '100', 'F100', 'A', '3', 'Fokker', 'Fokker 100', 44450, 39120, 100, true),
  ('F70', 'F70', 'F70', 'A', '3', 'Fokker', 'Fokker 70', 38100, 33530, 79, true),
  ('SU95', 'SU9', 'SU95', 'A', '4', 'Sukhoi', 'Sukhoi Superjet 100', 45880, 40370, 98, true),
  ('AT43', 'AT4', 'AT43', 'A', '4', 'ATR', 'ATR 42-300', 16700, 14700, 48, false),
  ('AT45', 'AT5', 'AT45', 'A', '4', 'ATR', 'ATR 42-500', 18600, 16370, 48, false),
  ('AT72', 'AT7', 'AT72', 'A', '4', 'ATR', 'ATR 72-500', 22500, 19800, 70, false),
  ('AT76', 'AT7', 'AT76', 'A', '4', 'ATR', 'ATR 72-600', 23000, 20240, 72, false),
  ('DH8A', 'DH1', 'DH8A', 'A', '4', 'De Havilland Canada', 'De Havilland Dash 8-100', 15650, 13770, 37, false),
  ('DH8B', 'DH2', 'DH8B', 'A', '4', 'De Havilland Canada', 'De Havilland Dash 8-200', 16470, 14490, 37, false),
  ('DH8C', 'DH3', 'DH8C', 'A', '4', 'De Havilland Canada', 'De Havilland Dash 8-300', 19500, 17160, 50, false),
  ('DH8D', 'DH4', 'DH8D', 'A', '4', 'De Havilland Canada', 'De Havilland Dash 8-400', 29260, 25750, 78, false),
  ('SF34', 'SF3', 'SF34', 'A', '4', 'Saab', 'Saab 340', 13150, 11570, 34, false),
  ('JS41', 'J41', 'JS41', 'A', '4', 'British Aerospace', 'British Aerospace Jetstream 41', 10900, 9590, 29, false),
  ('B190', 'BEH', 'B190', 'A', '4', 'Beechcraft', 'Beechcraft 1900D', 7760, 6830, 19, false),
  ('D328', 'D38', 'D328', 'A', '4', 'Dornier', 'Dornier 328', 13990, 12310, 32, false),
  ('E120', 'EM2', 'E120', 'A', '4', 'Embraer', 'Embraer EMB-120 Brasilia', 11990, 10550, 30, false),
  ('F50', 'F50', 'F50', 'A', '4', 'Fokker', 'Fokker 50', 20820, 18320, 50, false),
  ('C208', 'CNC', 'C208', 'A', '4', 'Cessna', 'Cessna 208 Caravan', 3970, 3490, 9, false),
  ('PC12', 'PL2', 'PC12', 'A', '4', 'Pilatus', 'Pilatus PC-12', 4740, 4170, 9, false),
  ('DHC6', 'DHT', 'DHC6', 'A', '4', 'De Havilland Canada', 'De Havilland Twin Otter', 5670, 4990, 19, false),
  ('A306', 'AB6', 'A306', 'E', '3', 'Airbus', 'Airbus A300-600', 171700, 151100, 266, true),
  ('A310', '310', 'A310', 'E', '3', 'Airbus', 'Airbus A310-300', 164000, 144320, 220, true),
  ('A332', '332', 'A332', 'G', '4', 'Airbus', 'Airbus A330-200', 242000, 212960, 246, true),
  ('A333', '333', 'A333', 'G', '4', 'Airbus', 'Airbus A330-300', 242000, 212960, 277, true),
  ('A338', '338', 'A338', 'G', '4', 'Airbus', 'Airbus A330-800neo', 251000, 220880, 257, true),
  ('A339', '339', 'A339', 'G', '4', 'Airbus', 'Airbus A330-900neo', 251000, 220880, 287, true),
  ('A342', '342', 'A342', 'G', '3', 'Airbus', 'Airbus A340-200', 275000, 242000, 240, true),
  ('A343', '343', 'A343', 'G', '3', 'Airbus', 'Airbus A340-300', 276500, 243320, 277, true),
  ('A345', '345', 'A345', 'H', '4', 'Airbus', 'Airbus A340-500', 380000, 334400, 313, true),
  ('A346', '346', 'A346', 'H', '4', 'Airbus', 'Airbus A340-600', 380000, 334400, 380, true),
  ('A359', '359', 'A359', 'G', '4', 'Airbus', 'Airbus A350-900', 283000, 249040, 325, true),
  ('A35K', '351', 'A35K', 'H', '4', 'Airbus', 'Airbus A350-1000', 319000, 280720, 366, true),
  ('A388', '388', 'A388', 'J', '4', 'Airbus', 'Airbus A380-800', 575000, 506000, 520, true),
  ('B744', '744', 'B744', 'H', '3', 'Boeing', 'Boeing 747-400', 396890, 349260, 416, true),
  ('B748', '74H', 'B748', 'H', '4', 'Boeing', 'Boeing 747-8 Intercontinental', 447700, 393980, 410, true),
  ('B762', '762', 'B762', 'D', '3', 'Boeing', 'Boeing 767-200', 142880, 125730, 181, true),
  ('B763', '763', 'B763', 'E', '3', 'Boeing', 'Boeing 767-300', 186880, 164450, 218, true),
  ('B764', '764', 'B764', 'F', '3', 'Boeing', 'Boeing 767-400', 204120, 179630, 245, true),
  ('B772', '772', 'B772', 'G', '4', 'Boeing', 'Boeing 777-200', 247200, 217540, 305, true),
  ('B773', '773', 'B773', 'G', '4', 'Boeing', 'Boeing 777-300', 299370, 263450, 368, true),
  ('B77L', '77L', 'B77L', 'H', '4', 'Boeing', 'Boeing 777-200LR', 347450, 305760, 301, true),
  ('B77W', '77W', 'B77W', 'H', '4', 'Boeing', 'Boeing 777-300ER', 351530, 309350, 396, true),
  ('B788', '788', 'B788', 'G', '4', 'Boeing', 'Boeing 787-8 Dreamliner', 227930, 200580, 242, true),
  ('B789', '789', 'B789', 'G', '4', 'Boeing', 'Boeing 787-9 Dreamliner', 254011, 223530, 290, true),
  ('B78X', '78X', 'B78X', 'G', '4', 'Boeing', 'Boeing 787-10 Dreamliner', 254011, 223530, 330, true),
  ('MD11', 'M11', 'MD11', 'G', '3', 'McDonnell Douglas', 'McDonnell Douglas MD-11', 285990, 251670, 293, true),
  ('A124', 'A4F', 'A124', 'H', '3', 'Antonov', 'Antonov An-124 Ruslan (cargo)', 402000, 353760, NULL, false),
  ('B77F', '77X', 'B77L', 'H', '4', 'Boeing', 'Boeing 777 Freighter', 347800, 306060, NULL, false),
  ('B74F', '74Y', 'B744', 'H', '3', 'Boeing', 'Boeing 747-400 Freighter', 396890, 349260, NULL, false),
  ('B76F', '76X', 'B763', 'E', '3', 'Boeing', 'Boeing 767-300 Freighter', 186880, 164450, NULL, false),
  ('A33F', '33X', 'A332', 'G', '4', 'Airbus', 'Airbus A330-200 Freighter', 233000, 205040, NULL, false),
  ('C25A', 'CNJ', 'C25A', 'A', '4', 'Cessna', 'Cessna Citation CJ2', 6300, 5540, 7, false),
  ('C525', 'CNJ', 'C525', 'A', '4', 'Cessna', 'Cessna CitationJet', 4900, 4310, 6, false),
  ('C56X', 'CNJ', 'C56X', 'A', '4', 'Cessna', 'Cessna Citation Excel', 9072, 7980, 9, false),
  ('C680', 'CNJ', 'C680', 'A', '4', 'Cessna', 'Cessna Citation Sovereign', 13700, 12060, 9, false),
  ('C750', 'CNJ', 'C750', 'A', '4', 'Cessna', 'Cessna Citation X', 16420, 14450, 9, false),
  ('GLF4', 'GJ4', 'GLF4', 'A', '4', 'Gulfstream', 'Gulfstream IV', 33200, 29220, 14, false),
  ('GLF5', 'GJ5', 'GLF5', 'A', '4', 'Gulfstream', 'Gulfstream V', 41100, 36170, 16, false),
  ('GLF6', 'GJ6', 'GLF6', 'A', '4', 'Gulfstream', 'Gulfstream G650', 45200, 39780, 18, false),
  ('GLEX', 'CL6', 'GLEX', 'A', '4', 'Bombardier', 'Bombardier Global Express', 44200, 38900, 17, false),
  ('GL5T', 'CL5', 'GL5T', 'A', '4', 'Bombardier', 'Bombardier Global 5000', 41900, 36870, 16, false),
  ('CL35', 'CL3', 'CL35', 'A', '4', 'Bombardier', 'Bombardier Challenger 350', 18400, 16190, 10, false),
  ('CL60', 'CL6', 'CL60', 'A', '4', 'Bombardier', 'Bombardier Challenger 604', 21500, 18920, 12, false),
  ('LJ45', 'LRJ', 'LJ45', 'A', '4', 'Bombardier', 'Learjet 45', 9750, 8580, 9, false),
  ('LJ75', 'LRJ', 'LJ75', 'A', '4', 'Bombardier', 'Learjet 75', 9760, 8590, 9, false),
  ('FA7X', 'FA7', 'FA7X', 'A', '4', 'Dassault', 'Dassault Falcon 7X', 31300, 27540, 14, false),
  ('FA50', 'FA5', 'FA50', 'A', '4', 'Dassault', 'Dassault Falcon 50', 18500, 16280, 9, false),
  ('F900', 'F9X', 'F900', 'A', '4', 'Dassault', 'Dassault Falcon 900', 22000, 19360, 14, false),
  ('E50P', 'E50', 'E50P', 'A', '4', 'Embraer', 'Embraer Phenom 100', 4750, 4180, 6, false),
  ('E55P', 'E55', 'E55P', 'A', '4', 'Embraer', 'Embraer Phenom 300', 8150, 7170, 9, false),
  ('H25B', 'H25', 'H25B', 'A', '4', 'Hawker Beechcraft', 'Hawker 800', 12700, 11180, 9, false),
  ('HDJT', 'HDJ', 'HDJT', 'A', '4', 'Honda', 'HondaJet', 4800, 4220, 5, false),
  ('PC24', 'PL4', 'PC24', 'A', '4', 'Pilatus', 'Pilatus PC-24', 8300, 7300, 10, false);

CREATE TEMP TABLE new_airline (code citext PRIMARY KEY) ON COMMIT DROP;

INSERT INTO new_airline VALUES
  ('AAF'), ('AAH'), ('AAL'), ('AAN'), ('AAR'), ('AAS'), ('AAW'), ('AAY'), ('ABD'), ('ABE'), ('ABG'), ('ABH'),
  ('ABQ'), ('ABR'), ('ABS'), ('ABX'), ('ABY'), ('ACA'), ('ACI'), ('ACL'), ('ADH'), ('ADK'), ('ADO'), ('ADR'),
  ('AEA'), ('AEB'), ('AEE'), ('AEH'), ('AEI'), ('AEJ'), ('AEL'), ('AEU'), ('AEW'), ('AEY'), ('AFG'), ('AFL'),
  ('AFR'), ('AGN'), ('AGT'), ('AGX'), ('AHA'), ('AHK'), ('AHW'), ('AHY'), ('AIA'), ('AIC'), ('AIE'), ('AIP'),
  ('AIZ'), ('AJM'), ('AJO'), ('AJT'), ('AJX'), ('AKT'), ('AKX'), ('ALK'), ('ALT'), ('ALU'), ('ALX'), ('AMC'),
  ('AML'), ('AMT'), ('AMU'), ('AMW'), ('AMX'), ('ANA'), ('ANG'), ('ANK'), ('ANS'), ('ANT'), ('ANV'), ('ANZ'),
  ('AOC'), ('AOG'), ('AOT'), ('APD'), ('APP'), ('APW'), ('ARC'), ('ARD'), ('ARE'), ('ARF'), ('ARG'), ('ARP'),
  ('ART'), ('ASA'), ('ASD'), ('ASE'), ('ASJ'), ('ASQ'), ('ASU'), ('ATC'), ('ATI'), ('AUA'), ('AUB'), ('AUH'),
  ('AUI'), ('AUL'), ('AUR'), ('AUT'), ('AUZ'), ('AVA'), ('AVN'), ('AWA'), ('AWC'), ('AWE'), ('AWI'), ('AWQ'),
  ('AWU'), ('AXF'), ('AXK'), ('AXL'), ('AXM'), ('AXX'), ('AXY'), ('AYS'), ('AYZ'), ('AZA'), ('AZQ'), ('AZS'),
  ('AZW'), ('BAG'), ('BAW'), ('BBB'), ('BBC'), ('BBD'), ('BBO'), ('BBR'), ('BBT'), ('BCS'), ('BCY'), ('BDY'),
  ('BEE'), ('BEL'), ('BER'), ('BEW'), ('BFY'), ('BGL'), ('BGY'), ('BHP'), ('BHS'), ('BIE'), ('BIH'), ('BKP'),
  ('BLE'), ('BLF'), ('BLS'), ('BLV'), ('BLX'), ('BMA'), ('BMI'), ('BMJ'), ('BML'), ('BMM'), ('BMS'), ('BON'),
  ('BOT'), ('BPA'), ('BRC'), ('BRG'), ('BRJ'), ('BRQ'), ('BRT'), ('BRU'), ('BRZ'), ('BSY'), ('BTC'), ('BTI'),
  ('BTV'), ('BUC'), ('BVT'), ('BVU'), ('BWA'), ('BWG'), ('BZH'), ('CAH'), ('CAI'), ('CAJ'), ('CAL'), ('CAM'),
  ('CAW'), ('CBE'), ('CBF'), ('CCA'), ('CCG'), ('CCM'), ('CCP'), ('CDG'), ('CDP'), ('CEA'), ('CEB'), ('CES'),
  ('CFG'), ('CHH'), ('CHK'), ('CHP'), ('CHQ'), ('CIM'), ('CIR'), ('CIU'), ('CJA'), ('CJC'), ('CJT'), ('CKK'),
  ('CKS'), ('CLH'), ('CLW'), ('CLX'), ('CMI'), ('CMP'), ('CMY'), ('CND'), ('CNO'), ('CNW'), ('COA'), ('COM'),
  ('COY'), ('COZ'), ('CPA'), ('CPN'), ('CRD'), ('CRK'), ('CRL'), ('CRQ'), ('CSA'), ('CSC'), ('CSH'), ('CSN'),
  ('CSQ'), ('CST'), ('CSV'), ('CSZ'), ('CTN'), ('CUB'), ('CVC'), ('CWC'), ('CXA'), ('CXP'), ('CXS'), ('CXT'),
  ('CYH'), ('CYP'), ('DAE'), ('DAG'), ('DAH'), ('DAL'), ('DAN'), ('DAO'), ('DAT'), ('DBB'), ('DBK'), ('DET'),
  ('DHI'), ('DHK'), ('DHL'), ('DHX'), ('DIR'), ('DJA'), ('DJB'), ('DKN'), ('DLA'), ('DLH'), ('DMO'), ('DNM'),
  ('DNV'), ('DRD'), ('DRK'), ('DSM'), ('DTA'), ('DTH'), ('DTR'), ('DWT'), ('EAE'), ('EAF'), ('EAK'), ('EAY'),
  ('ECA'), ('ECC'), ('ECE'), ('EDW'), ('EEZ'), ('EGF'), ('EGJ'), ('EGU'), ('EIN'), ('ELG'), ('ELL'), ('ELO'),
  ('ELV'), ('ELY'), ('EMU'), ('EMX'), ('ENK'), ('ENT'), ('EQL'), ('ERG'), ('ERH'), ('ERO'), ('ERT'), ('ESK'),
  ('ESS'), ('ETD'), ('ETH'), ('EUP'), ('EVA'), ('EWG'), ('EXA'), ('EXK'), ('EXL'), ('EXS'), ('EXV'), ('EXY'),
  ('EZE'), ('EZS'), ('EZY'), ('FAB'), ('FBN'), ('FCA'), ('FCC'), ('FCL'), ('FCN'), ('FDX'), ('FEA'), ('FFR'),
  ('FFT'), ('FGE'), ('FHE'), ('FIF'), ('FIN'), ('FJI'), ('FLB'), ('FLI'), ('FLM'), ('FLY'), ('FPG'), ('FPO'),
  ('FRI'), ('FUA'), ('FWA'), ('FWL'), ('GAI'), ('GAL'), ('GAO'), ('GAP'), ('GBL'), ('GBU'), ('GES'), ('GFA'),
  ('GFG'), ('GFT'), ('GGN'), ('GHB'), ('GIP'), ('GLA'), ('GLG'), ('GLO'), ('GLP'), ('GLR'), ('GMI'), ('GNR'),
  ('GNT'), ('GOM'), ('GRG'), ('GRL'), ('GRN'), ('GRO'), ('GRP'), ('GSM'), ('GTI'), ('GUY'), ('GWI'), ('GWY'),
  ('GXL'), ('GZP'), ('HAL'), ('HAY'), ('HCW'), ('HCY'), ('HDA'), ('HEJ'), ('HER'), ('HFY'), ('HHA'), ('HHI'),
  ('HHK'), ('HHN'), ('HKS'), ('HLF'), ('HLI'), ('HLX'), ('HMS'), ('HSA'), ('HSE'), ('HSK'), ('HSV'), ('HVN'),
  ('HVY'), ('HWY'), ('HXL'), ('HZT'), ('IAA'), ('IAC'), ('IAT'), ('IAW'), ('IBB'), ('IBE'), ('ICB'), ('ICE'),
  ('ICL'), ('IDE'), ('IFC'), ('IKA'), ('ILN'), ('IMX'), ('INX'), ('IPR'), ('IRA'), ('IRB'), ('IRC'), ('IRK'),
  ('IRM'), ('IRP'), ('ISA'), ('ISG'), ('ISR'), ('ISS'), ('ISV'), ('ISW'), ('ITK'), ('IWD'), ('IWY'), ('IYE'),
  ('JAA'), ('JAC'), ('JAF'), ('JAI'), ('JAL'), ('JAT'), ('JAV'), ('JBA'), ('JBU'), ('JCS'), ('JET'), ('JEV'),
  ('JEX'), ('JGO'), ('JKK'), ('JLX'), ('JOL'), ('JSA'), ('JST'), ('JTA'), ('JTG'), ('JTY'), ('JUB'), ('JVA'),
  ('JZA'), ('KAC'), ('KAJ'), ('KAL'), ('KAP'), ('KAR'), ('KAT'), ('KBA'), ('KCA'), ('KDC'), ('KFA'), ('KGA'),
  ('KGL'), ('KHB'), ('KHK'), ('KHM'), ('KHO'), ('KIL'), ('KKK'), ('KLA'), ('KLC'), ('KLM'), ('KMF'), ('KMO'),
  ('KMV'), ('KMZ'), ('KNI'), ('KNX'), ('KOR'), ('KQA'), ('KRP'), ('KRT'), ('KYV'), ('KZR'), ('LAA'), ('LAB'),
  ('LAJ'), ('LAL'), ('LAM'), ('LAN'), ('LAO'), ('LAP'), ('LBC'), ('LBH'), ('LBT'), ('LBY'), ('LCD'), ('LCO'),
  ('LDA'), ('LDE'), ('LDI'), ('LER'), ('LGL'), ('LGW'), ('LIA'), ('LID'), ('LIL'), ('LKN'), ('LLB'), ('LLC'),
  ('LLM'), ('LLP'), ('LLR'), ('LNI'), ('LNK'), ('LOF'), ('LOG'), ('LOT'), ('LPE'), ('LPR'), ('LPV'), ('LRC'),
  ('LRS'), ('LRT'), ('LTE'), ('LTO'), ('LUR'), ('LVG'), ('LXG'), ('LXR'), ('LYC'), ('LYN'), ('LZB'), ('MAH'),
  ('MAK'), ('MAS'), ('MAU'), ('MBN'), ('MCK'), ('MCM'), ('MDA'), ('MDG'), ('MDJ'), ('MDL'), ('MDV'), ('MEA'),
  ('MEP'), ('MES'), ('MGL'), ('MGX'), ('MHZ'), ('MKA'), ('MLA'), ('MLD'), ('MMZ'), ('MNA'), ('MNJ'), ('MON'),
  ('MOV'), ('MPD'), ('MPH'), ('MPX'), ('MRS'), ('MRT'), ('MSA'), ('MSC'), ('MSI'), ('MSR'), ('MTC'), ('MUI'),
  ('MVD'), ('MXA'), ('MXL'), ('MYD'), ('MYT'), ('MYW'), ('MZS'), ('NAO'), ('NAX'), ('NBK'), ('NCA'), ('NDC'),
  ('NEA'), ('NES'), ('NFA'), ('NGA'), ('NIG'), ('NJS'), ('NKA'), ('NKF'), ('NKS'), ('NLY'), ('NMB'), ('NOE'),
  ('NOS'), ('NRD'), ('NSE'), ('NTW'), ('NVR'), ('NWA'), ('NWR'), ('NWS'), ('NWZ'), ('NYL'), ('OAE'), ('OAI'),
  ('OAL'), ('OAS'), ('OAV'), ('OAW'), ('OCA'), ('OCM'), ('ODS'), ('OEA'), ('OHK'), ('OHY'), ('OKS'), ('OLA'),
  ('OLT'), ('OMS'), ('OOM'), ('ORB'), ('ORF'), ('ORJ'), ('ORX'), ('OTL'), ('OZJ'), ('PAA'), ('PAC'), ('PAL'),
  ('PAO'), ('PBA'), ('PBU'), ('PCO'), ('PDC'), ('PDF'), ('PDK'), ('PEL'), ('PEN'), ('PFR'), ('PFZ'), ('PGA'),
  ('PGP'), ('PGT'), ('PHG'), ('PIA'), ('PIC'), ('PIR'), ('PJS'), ('PLR'), ('PMN'), ('PMT'), ('PNF'), ('POT'),
  ('PPW'), ('PRF'), ('PRI'), ('PRZ'), ('PSA'), ('PSV'), ('PTN'), ('PUA'), ('QCL'), ('QFA'), ('QQA'), ('QTR'),
  ('QXE'), ('RAE'), ('RAM'), ('RBA'), ('RCH'), ('REA'), ('REU'), ('RFR'), ('RGL'), ('RIO'), ('RJA'), ('RKH'),
  ('RLA'), ('RLE'), ('RML'), ('RMV'), ('RNA'), ('RNV'), ('ROI'), ('RON'), ('ROT'), ('RPA'), ('RPB'), ('RPH'),
  ('RPK'), ('RSI'), ('RSL'), ('RSN'), ('RSO'), ('RSY'), ('RTM'), ('RUS'), ('RVL'), ('RWD'), ('RWZ'), ('RYL'),
  ('RYN'), ('RYR'), ('RYW'), ('RZL'), ('RZO'), ('SAA'), ('SAH'), ('SAI'), ('SAS'), ('SAT'), ('SAY'), ('SBG'),
  ('SBI'), ('SBU'), ('SCP'), ('SCW'), ('SCX'), ('SDM'), ('SDR'), ('SEQ'), ('SER'), ('SEU'), ('SEY'), ('SFB'),
  ('SFR'), ('SGB'), ('SGK'), ('SGY'), ('SHU'), ('SHY'), ('SIA'), ('SIB'), ('SIH'), ('SIT'), ('SKI'), ('SKU'),
  ('SKW'), ('SKX'), ('SKY'), ('SLA'), ('SLI'), ('SLK'), ('SLL'), ('SLM'), ('SMX'), ('SNB'), ('SNC'), ('SNG'),
  ('SNJ'), ('SOL'), ('SOO'), ('SOV'), ('SPM'), ('SRH'), ('SRJ'), ('SRL'), ('SRQ'), ('SRU'), ('SSV'), ('STQ'),
  ('STY'), ('SUD'), ('SUF'), ('SUS'), ('SVA'), ('SVK'), ('SVR'), ('SWA'), ('SWD'), ('SWG'), ('SWN'), ('SWR'),
  ('SWV'), ('SWX'), ('SXD'), ('SXR'), ('SXS'), ('SYL'), ('SYR'), ('SYX'), ('TAE'), ('TAI'), ('TAK'), ('TAO'),
  ('TAP'), ('TAR'), ('TAY'), ('TBG'), ('TBM'), ('TCG'), ('TCV'), ('TCW'), ('TCX'), ('TDK'), ('TDM'), ('TFL'),
  ('TGA'), ('TGV'), ('TGW'), ('TGZ'), ('THE'), ('THJ'), ('THT'), ('THY'), ('TJK'), ('TJT'), ('TLR'), ('TMA'),
  ('TMG'), ('TMP'), ('TNA'), ('TNB'), ('TNO'), ('TNR'), ('TOM'), ('TOS'), ('TPA'), ('TPV'), ('TRA'), ('TRS'),
  ('TRZ'), ('TSC'), ('TSG'), ('TSO'), ('TUA'), ('TUB'), ('TUP'), ('TUX'), ('TVF'), ('TVL'), ('TVP'), ('TVQ'),
  ('TVR'), ('TVS'), ('TWI'), ('TWN'), ('TYA'), ('TYR'), ('UAE'), ('UAL'), ('UBA'), ('UCA'), ('UDC'), ('UDN'),
  ('UIA'), ('UKM'), ('UKR'), ('UKS'), ('UKW'), ('UPS'), ('URG'), ('URN'), ('USA'), ('UTA'), ('UTN'), ('UVG'),
  ('UYA'), ('UYC'), ('UZB'), ('VAL'), ('VAP'), ('VAS'), ('VAV'), ('VBA'), ('VBW'), ('VDA'), ('VEX'), ('VID'),
  ('VIK'), ('VIM'), ('VIR'), ('VKG'), ('VLE'), ('VLG'), ('VLK'), ('VLM'), ('VLO'), ('VLU'), ('VNZ'), ('VOA'),
  ('VOE'), ('VOG'), ('VOZ'), ('VRG'), ('VRR'), ('VSP'), ('VSV'), ('VTA'), ('VUN'), ('VVA'), ('VXG'), ('WAK'),
  ('WAU'), ('WAV'), ('WCP'), ('WCR'), ('WCW'), ('WDY'), ('WI'), ('WIA'), ('WIF'), ('WJA'), ('WLC'), ('WLG'),
  ('WOA'), ('WRC'), ('WRT'), ('WSG'), ('WSP'), ('WTA'), ('WWD'), ('WWI'), ('WZZ'), ('XAA'), ('XLA'), ('XXH'),
  ('XXI'), ('YNH'), ('YZR'), ('ZAK');

-- a. Existing rows of the generic types get the generic values.
UPDATE metadata."AircraftType" t
SET "IataCode" = n.iata, "IataSubCode" = NULL, "IcaoCode" = n.icao, "SizeCategory" = n.size_category,
    "NoiseCategory" = n.noise_category, "Manufacturer" = n.manufacturer, "Model" = n.model, "Mtow" = n.mtow,
    "LandingWeight" = n.landing_weight, "SeatCapacity" = n.seat_capacity, "IsBridgeRequired" = n.is_bridge_required
FROM new_type n
WHERE t."Code" = n.code;

-- b. Flights. new_type_of maps every old type code (and every generic one) to a generic type code or NULL.
CREATE TEMP TABLE new_type_of ON COMMIT DROP AS
SELECT ot."Code" AS old_code, COALESCE(same.code, by_icao.code) AS new_code
FROM metadata."AircraftType" ot
LEFT JOIN new_type same ON same.code = ot."Code"
LEFT JOIN new_type by_icao ON by_icao.code = ot."IcaoCode";

UPDATE ops."ArrivalFlight" f
SET "AircraftTypeCode" = m.new_code,
    "AircraftCode" = (SELECT a."Code" FROM metadata."Aircraft" a
                      WHERE a."AircraftTypeCode" = m.new_code AND a."Code" LIKE 'QX%'
                      ORDER BY md5(f."Id"::text || a."Code") LIMIT 1)
FROM new_type_of m
WHERE m.old_code = f."AircraftTypeCode"
  AND (f."AircraftCode" IS NULL OR f."AircraftCode" NOT LIKE 'QX%');

UPDATE ops."DepartureFlight" f
SET "AircraftTypeCode" = m.new_code,
    "AircraftCode" = (SELECT a."Code" FROM metadata."Aircraft" a
                      WHERE a."AircraftTypeCode" = m.new_code AND a."Code" LIKE 'QX%'
                      ORDER BY md5(f."Id"::text || a."Code") LIMIT 1)
FROM new_type_of m
WHERE m.old_code = f."AircraftTypeCode"
  AND (f."AircraftCode" IS NULL OR f."AircraftCode" NOT LIKE 'QX%');

-- Flights that name an old aircraft but no type: the aircraft is dropped.
UPDATE ops."ArrivalFlight" SET "AircraftCode" = NULL WHERE "AircraftCode" IS NOT NULL AND "AircraftCode" NOT LIKE 'QX%';
UPDATE ops."DepartureFlight" SET "AircraftCode" = NULL WHERE "AircraftCode" IS NOT NULL AND "AircraftCode" NOT LIKE 'QX%';

UPDATE ops."SeasonalFlightScheduleArrivalFlight" s SET "AircraftTypeCode" = m.new_code
FROM new_type_of m WHERE m.old_code = s."AircraftTypeCode" AND m.new_code IS DISTINCT FROM s."AircraftTypeCode";
UPDATE ops."SeasonalFlightScheduleDepartureFlight" s SET "AircraftTypeCode" = m.new_code
FROM new_type_of m WHERE m.old_code = s."AircraftTypeCode" AND m.new_code IS DISTINCT FROM s."AircraftTypeCode";
UPDATE ops."SeasonalFlightScheduleArrivalFlight" SET "AircraftTypeCode" = NULL
WHERE "AircraftTypeCode" IS NOT NULL AND "AircraftTypeCode" NOT IN (SELECT code FROM new_type);
UPDATE ops."SeasonalFlightScheduleDepartureFlight" SET "AircraftTypeCode" = NULL
WHERE "AircraftTypeCode" IS NOT NULL AND "AircraftTypeCode" NOT IN (SELECT code FROM new_type);

-- c. Old aircraft, then old aircraft types, then unused old airlines.
DELETE FROM metadata."Aircraft" WHERE "Code" NOT LIKE 'QX%';

DELETE FROM metadata."AircraftType" WHERE "Code" NOT IN (SELECT code FROM new_type);

DELETE FROM metadata."Airline" al
WHERE al."Code" NOT IN (SELECT code FROM new_airline)
  AND NOT EXISTS (SELECT 1 FROM ops."ArrivalFlight" f WHERE f."AirlineCode" = al."Code" OR f."OperatingAirlineCode" = al."Code")
  AND NOT EXISTS (SELECT 1 FROM ops."DepartureFlight" f WHERE f."AirlineCode" = al."Code" OR f."OperatingAirlineCode" = al."Code")
  AND NOT EXISTS (SELECT 1 FROM ops."ArrivalCodeShare" c WHERE c."AirlineCode" = al."Code")
  AND NOT EXISTS (SELECT 1 FROM ops."DepartureCodeShare" c WHERE c."AirlineCode" = al."Code")
  AND NOT EXISTS (SELECT 1 FROM ops."SeasonalFlightScheduleArrivalFlight" s WHERE s."AirlineCode" = al."Code")
  AND NOT EXISTS (SELECT 1 FROM ops."SeasonalFlightScheduleDepartureFlight" s WHERE s."AirlineCode" = al."Code")
  AND NOT EXISTS (SELECT 1 FROM metadata."Aircraft" a WHERE a."AirlineCode" = al."Code")
  AND NOT EXISTS (SELECT 1 FROM metadata."Airline" ch WHERE ch."ParentAirlineCode" = al."Code" AND ch."Code" <> al."Code");

-- Result
SELECT (SELECT count(*) FROM metadata."Aircraft") AS aircraft,
       (SELECT count(*) FROM metadata."AircraftType") AS aircraft_types,
       (SELECT count(*) FROM metadata."Airline") AS airlines;

-- Old airlines that stayed because something still uses them.
SELECT "Code", "Name" FROM metadata."Airline" WHERE "Code" NOT IN (SELECT code FROM new_airline) ORDER BY "Code";

COMMIT;