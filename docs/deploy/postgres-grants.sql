-- OPTIONAL example for the separate-roles setup; the deploy does not run it.
-- Gives one run time role the rights it needs in ONE database, and takes everyone else out of that database.
-- Run as sc_aero_migrator (the owner of the database), connected to the database to change:
--
--   psql -v ON_ERROR_STOP=1 -U sc_aero_migrator -d "ZMA_AERO_FLIGHT" \
--        -v db=ZMA_AERO_FLIGHT -v role=sc_aero_flight -v access=readwrite -f postgres-grants.sql
--
--   access=readwrite   tables and sequences: SELECT, INSERT, UPDATE, DELETE (sequences: USAGE, SELECT, UPDATE)
--   access=readonly    tables: SELECT only. Used for the tenant catalog database `tenant`.
--
-- postgres-setup.sh grants runs it for the catalog and for every tenant database. It is safe to run again, and it must run
-- after every migration run that creates a database (a new tenant): the default privileges set here make later tables and
-- schemas of the migrator reach the role by themselves, but a database created later has none yet.
--
-- The role gets: CONNECT, USAGE on every schema, DML on tables and sequences as above. It does not get: CREATE on a
-- schema or the database, TRUNCATE, REFERENCES, TRIGGER, ownership (so no DROP, no ALTER), nor the migration history table.

\set ON_ERROR_STOP on

\if :{?db}
\else
  \echo 'db is not set'
  \quit 1
\endif
\if :{?role}
\else
  \echo 'role is not set'
  \quit 1
\endif
\if :{?access}
\else
  \echo 'access is not set (readwrite or readonly)'
  \quit 1
\endif

-- readwrite -> 1, readonly -> 0, anything else stops.
SELECT (:'access' = 'readwrite')::int AS rw, (:'access' = 'readonly')::int AS ro \gset
SELECT (:rw + :ro = 0)::int AS bad \gset
\if :bad
  \echo 'access must be readwrite or readonly'
  \quit 1
\endif

-- Who may connect: the migrator (owner) and this one role. A database is created with CONNECT for everybody.
REVOKE ALL ON DATABASE :"db" FROM PUBLIC;
GRANT CONNECT ON DATABASE :"db" TO :"role";
-- A role never has CREATE here. (The public schema of PostgreSQL 15 and later gives nobody CREATE already; this makes it explicit.)
REVOKE CREATE ON SCHEMA public FROM PUBLIC;

-- Schemas that exist now.
SELECT format('GRANT USAGE ON SCHEMA %I TO %I', nspname, :'role')
FROM pg_namespace
WHERE nspname !~ '^pg_' AND nspname <> 'information_schema'
\gexec

-- Tables and sequences that exist now.
SELECT format('GRANT %s ON ALL TABLES IN SCHEMA %I TO %I',
              CASE WHEN :rw = 1 THEN 'SELECT, INSERT, UPDATE, DELETE' ELSE 'SELECT' END, nspname, :'role')
FROM pg_namespace
WHERE nspname !~ '^pg_' AND nspname <> 'information_schema'
\gexec

SELECT format('GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA %I TO %I', nspname, :'role')
FROM pg_namespace
WHERE nspname !~ '^pg_' AND nspname <> 'information_schema' AND :rw = 1
\gexec

-- Tables, sequences and schemas the migrator creates later, in any schema (also a schema that does not exist yet).
ALTER DEFAULT PRIVILEGES FOR ROLE sc_aero_migrator GRANT USAGE ON SCHEMAS TO :"role";
SELECT format('ALTER DEFAULT PRIVILEGES FOR ROLE sc_aero_migrator GRANT %s ON TABLES TO %I',
              CASE WHEN :rw = 1 THEN 'SELECT, INSERT, UPDATE, DELETE' ELSE 'SELECT' END, :'role')
\gexec
SELECT format('ALTER DEFAULT PRIVILEGES FOR ROLE sc_aero_migrator GRANT USAGE, SELECT, UPDATE ON SEQUENCES TO %I', :'role')
WHERE :rw = 1
\gexec

-- The history of the migrations is for the migrator only.
SELECT format('REVOKE ALL ON %s FROM %I', c.oid::regclass, :'role')
FROM pg_class c
JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE c.relkind = 'r' AND c.relname = 'MigrationHistory' AND n.nspname !~ '^pg_' AND n.nspname <> 'information_schema'
\gexec
