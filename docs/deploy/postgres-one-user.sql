-- The one PostgreSQL user of the deploy: the migrations and every service connect with it (GitHub variable DB_USER, secret
-- DB_PASSWORD). Run as the PostgreSQL superuser, connected to the database `postgres`; pass the password as a psql variable
-- (never write it into this file) and the user name you chose:
--
--   psql -v ON_ERROR_STOP=1 -U postgres -d postgres -v db_user=aero -v db_password=... -f postgres-one-user.sql
--
-- CREATEDB is needed because the migrations create the per-tenant databases ({tenantId}_AERO_FLIGHT, ...). The user is not a
-- superuser. It owns the empty catalog database `tenant`; the tenant databases it creates are owned by it too.
-- Can be run again: it sets the password and attributes again, so it also rotates the password.

\set ON_ERROR_STOP on

SELECT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = :'db_user') AS role_exists \gset
\if :role_exists
  ALTER ROLE :"db_user" WITH LOGIN CREATEDB NOSUPERUSER PASSWORD :'db_password';
\else
  CREATE ROLE :"db_user" WITH LOGIN CREATEDB NOSUPERUSER PASSWORD :'db_password';
\endif

SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = 'tenant') AS db_exists \gset
\if :db_exists
  ALTER DATABASE tenant OWNER TO :"db_user";
\else
  CREATE DATABASE tenant OWNER :"db_user";
\endif
