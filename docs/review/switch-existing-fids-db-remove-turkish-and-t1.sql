-- Optional clean-up of an EXISTING FIDS tenant database after the switch to the fictional airport ZMA.
-- NOT run by anything. Review, back up, and run by hand against one FIDS database (psql -1 -f this-file).
--
-- The seeders only add (languages, texts) or add and correct by name (display clients); they never delete.
-- A database seeded before this change therefore still holds the Turkish language and the T1_* display clients.
-- A fresh ZMA database never gets them, so this file is only for a database you keep.
--
-- Not covered: settings that name 'tr' (the default language and the language rotation, FidsSetting rows).
-- Look at them first:  SELECT "Key", "Value" FROM "FidsSetting" WHERE "Value" ILIKE '%tr%';  and reset them to English.

BEGIN;

-- Screens that use the Turkish language must be pointed elsewhere first.
UPDATE "DisplayClient" SET "Language" = NULL WHERE "Language" = 'tr';

DELETE FROM "ScreenTranslation" WHERE "LanguageCode" = 'tr';
DELETE FROM "ScreenLanguage" WHERE "Code" = 'tr';

-- Only the seeded T1 screens; a screen the admin made or renamed is not touched.
DELETE FROM "DisplayClient" WHERE "Name" LIKE 'T1\_%';

-- The seeder remembers what it already seeded. Without 'tr' in the list it stays gone (the built-in list no longer has it).
COMMIT;
