#!/bin/sh
# One-shot database setup of the compose stack (service db-roles and db-grants). Needs the psql client (postgres image).
#
#   postgres-setup.sh roles    create or update the roles (postgres-roles.sql), as the superuser
#   postgres-setup.sh grants   give each role its rights in the catalog and in every tenant database (postgres-grants.sql),
#                              as sc_aero_migrator
#
# Environment: PGHOST (default postgres), POSTGRES_USER (default postgres), POSTGRES_PASSWORD, MIGRATOR_PASSWORD,
# FLIGHT_DB_PASSWORD, FIDS_DB_PASSWORD, SCANNER_DB_PASSWORD, TEXTPARSER_DB_PASSWORD.
set -eu

dir=$(dirname "$0")
export PGHOST="${PGHOST:-postgres}"

case "${1:-}" in
roles)
  export PGPASSWORD="$POSTGRES_PASSWORD"
  psql -v ON_ERROR_STOP=1 -U "${POSTGRES_USER:-postgres}" -d postgres \
    -v migrator_password="$MIGRATOR_PASSWORD" \
    -v flight_password="$FLIGHT_DB_PASSWORD" \
    -v fids_password="$FIDS_DB_PASSWORD" \
    -v scanner_password="$SCANNER_DB_PASSWORD" \
    -v textparser_password="$TEXTPARSER_DB_PASSWORD" \
    -f "$dir/postgres-roles.sql"
  echo "roles are in place"
  ;;
grants)
  export PGPASSWORD="$MIGRATOR_PASSWORD"
  grant() { # database role access
    echo "grants: $2 $3 on $1"
    psql -v ON_ERROR_STOP=1 -q -U sc_aero_migrator -d "$1" -v db="$1" -v role="$2" -v access="$3" -f "$dir/postgres-grants.sql" </dev/null
  }
  # Every role reads the tenant catalog.
  for role in sc_aero_flight sc_fids_user sc_aero_scanner sc_aero_textparser; do
    grant tenant "$role" readonly
  done
  # {tenantId}_AERO_FLIGHT and so on: a database is found by its suffix, so a new tenant needs nothing more than a run.
  each_database() { # suffix role
    psql -At -U sc_aero_migrator -d tenant -c "SELECT datname FROM pg_database WHERE right(datname, ${#1}) = '$1' ORDER BY 1" |
      while IFS= read -r database; do grant "$database" "$2" readwrite; done
  }
  each_database _AERO_FLIGHT sc_aero_flight
  each_database _AERO_FIDS sc_fids_user
  each_database _AERO_SCANNER sc_aero_scanner
  each_database _AERO_TEXTPARSER sc_aero_textparser
  echo "grants are in place"
  ;;
*)
  echo "usage: $0 roles|grants" >&2
  exit 2
  ;;
esac
