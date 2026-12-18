-- PostgreSQL roles of Aero: one privileged role for the migrations, one restricted role per service.
-- Run as the PostgreSQL superuser, connected to the database `postgres`, with psql variables for the passwords
-- (never write a password into this file):
--
--   psql -v ON_ERROR_STOP=1 -U postgres -d postgres \
--        -v migrator_password=... -v flight_password=... -v fids_password=... \
--        -v scanner_password=... -v textparser_password=... -f postgres-roles.sql
--
-- It can be run again at any time (it creates what is missing and sets the passwords and attributes again), so it also
-- rotates passwords. In the compose files the one-shot service `db-roles` runs it through postgres-setup.sh.
--
--   sc_aero_migrator    LOGIN CREATEDB, no superuser. Runs every *.Migrations project and the grants, owns the tenant
--                       catalog database `tenant` and every tenant database ({tenantId}_AERO_FLIGHT, ...).
--   sc_aero_flight      run time role of the Flight API (and of Flight migrations' tenant databases `*_AERO_FLIGHT`).
--   sc_fids_user        run time role of FIDS (`*_AERO_FIDS`).
--   sc_aero_scanner     run time role of Scanner API and data exchange (`*_AERO_SCANNER`).
--   sc_aero_textparser  run time role of the Text Message Parser API (`*_AERO_TEXTPARSER`).
--
-- The run time roles have no attribute at all (no CREATEDB, CREATEROLE, REPLICATION, BYPASSRLS). What each may do in
-- which database is set by postgres-grants.sql, which runs after every migration.

\set ON_ERROR_STOP on

-- The passwords must be given.
\if :{?migrator_password}
\else
  \echo 'migrator_password is not set'
  \quit 1
\endif
\if :{?flight_password}
\else
  \echo 'flight_password is not set'
  \quit 1
\endif
\if :{?fids_password}
\else
  \echo 'fids_password is not set'
  \quit 1
\endif
\if :{?scanner_password}
\else
  \echo 'scanner_password is not set'
  \quit 1
\endif
\if :{?textparser_password}
\else
  \echo 'textparser_password is not set'
  \quit 1
\endif

-- Create the roles that are missing.
SELECT format('CREATE ROLE %I', r)
FROM (VALUES ('sc_aero_migrator'), ('sc_aero_flight'), ('sc_fids_user'), ('sc_aero_scanner'), ('sc_aero_textparser')) AS v(r)
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = r)
\gexec

ALTER ROLE sc_aero_migrator   WITH LOGIN CREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'migrator_password';
ALTER ROLE sc_aero_flight     WITH LOGIN NOCREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'flight_password';
ALTER ROLE sc_fids_user       WITH LOGIN NOCREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'fids_password';
ALTER ROLE sc_aero_scanner    WITH LOGIN NOCREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'scanner_password';
ALTER ROLE sc_aero_textparser WITH LOGIN NOCREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'textparser_password';

-- The tenant catalog database. Aero.Tenant.Migrations fills it (as sc_aero_migrator). It is created here so that the
-- migrator owns it and the roles can be given access to it; the databases of the tenants are created by the migrations.
SELECT 'CREATE DATABASE tenant OWNER sc_aero_migrator'
WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname = 'tenant')
\gexec

-- Nobody else is the owner (a database that an earlier setup created as another role is handed over).
ALTER DATABASE tenant OWNER TO sc_aero_migrator;

-- The maintenance database `postgres` is for the migrator (EF creates a tenant database through it) and the superuser only.
REVOKE CONNECT ON DATABASE postgres FROM PUBLIC;
GRANT CONNECT ON DATABASE postgres TO sc_aero_migrator;
