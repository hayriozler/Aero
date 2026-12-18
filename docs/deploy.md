# Deploying Aero

GitHub Actions builds the images, pushes them to `ghcr.io` and runs `docker compose` on your Linux server over SSH.

```
push to main ──► test ──► build + push 13 images (tag = commit sha, and latest) ──► deploy (ssh) ──► server
                                                                                      │
              /opt/aero/deploy/docker-compose.yml          file A  Flight + FIDS     ◄┘  ./deploy/deploy.sh
              /opt/aero/deploy/docker-compose.scanner.yml  file B  Scanner + Text Message Parser
              /opt/aero/deploy/.env                        written by the workflow (mode 600, never committed)
              /opt/aero/docs/deploy/postgres-*             PostgreSQL role scripts that the compose files mount
```

| File | What |
| --- | --- |
| `.github/workflows/deploy.yml` | test, image build, deploy. Pull requests only test and build (no push, no deploy). |
| `deploy/docker-compose.yml` | **A**: postgres, rabbitmq, `db-roles`, tenant / flight / fids migrations, `db-grants`, flight-api, api-gateway, flight-web, fids-service |
| `deploy/docker-compose.scanner.yml` | **B**: scanner and text parser migrations, `db-grants`, scanner-api, textmessageparser-api, scanner-data-exchange, scanner-webapp |
| `deploy/deploy.sh` | runs on the server: pull, `up` of A, `up` of B, prune old images |
| `deploy/.env.example` | the names of all settings (no values) |
| `docs/deploy/postgres-roles.sql`, `postgres-grants.sql`, `postgres-setup.sh` | PostgreSQL roles and rights (see below) |

**File B joins the network of file A** (the external network `aero_net`) and uses A's `postgres`, `rabbitmq` and
`api-gateway` by their service names. It starts no database or broker of its own. A must be up and migrated before B starts
(`deploy.sh` does it in that order; by hand use `up -d --wait` on A first). Both files read the same `.env`.

Published ports (bound to `127.0.0.1` unless `BIND_ADDRESS` says otherwise): the gateway `8080`, Flight Web `8081`, FIDS `8082`,
Scanner Web `8083`. **Nothing else is published**: not flight-api, scanner-api, textmessageparser-api, postgres or rabbitmq. The
APIs also refuse a call that lacks the gateway header (`Gateway__SharedSecret`), so even a container on the network cannot use
them without the gateway.

## Server setup (once)

1. Docker Engine with Compose v2.20 or newer (`docker compose version`). A deploy user in the `docker` group
   (that is root-equivalent on the server: use a user only for this).
2. `sudo mkdir -p /opt/aero && sudo chown deploy:deploy /opt/aero`.
3. TLS in front: the web UIs set `Secure` cookies, so login works only over HTTPS. Terminate TLS on the host and forward to the
   loopback ports, for example with Caddy (`/etc/caddy/Caddyfile`):

   ```
   flight.example.com { reverse_proxy 127.0.0.1:8081 }
   fids.example.com   { reverse_proxy 127.0.0.1:8082 }
   scanner.example.com { reverse_proxy 127.0.0.1:8083 }
   api.example.com    { reverse_proxy 127.0.0.1:8080 }   # the gateway: handhelds and external systems
   ```

   The web hosts honour `X-Forwarded-*` (`ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`). Open only 22, 80 and 443 in the firewall.
   Docker bypasses `ufw` for published ports, which is one more reason they are bound to `127.0.0.1`.
4. An SSH key pair for the workflow: `ssh-keygen -t ed25519 -f aero-deploy -N ""`, put `aero-deploy.pub` into the deploy
   user's `~/.ssh/authorized_keys`, and keep the private key for the GitHub secret `SSH_PRIVATE_KEY`.
5. The host key the workflow must trust: on a machine you trust run `ssh-keyscan -p 22 your.server` and compare the fingerprint
   with `ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub` on the server. The verified lines go into the variable `SSH_KNOWN_HOSTS`.
   The workflow connects with `StrictHostKeyChecking=yes`, so a changed host key stops the deployment.

## GitHub settings

Create the environment **`Prd`** (Settings → Environments) and restrict it to the `main` branch; a reviewer rule is optional.
Everything below is a secret or variable **of that environment**. Letters, digits, `_`, `.` and `-` only (they end up in
connection strings); `TENANCY_ENCRYPTION_KEY` is base64. The workflow checks this and fails with the name of the setting.

| Variable | Meaning |
| --- | --- |
| `SSH_HOST`, `SSH_USER` | the server and the deploy user |
| `SSH_KNOWN_HOSTS` | verified `ssh-keyscan` output (see above) |
| `SSH_PORT` (optional, 22), `DEPLOY_PATH` (optional, `/opt/aero`) | |
| `BIND_ADDRESS`, `GATEWAY_PORT`, `FLIGHT_WEB_PORT`, `FIDS_WEB_PORT`, `SCANNER_WEB_PORT`, `RABBITMQ_USER` (optional) | defaults `127.0.0.1`, 8080, 8081, 8082, 8083, `aero` |

| Secret | Generate with | Used by |
| --- | --- | --- |
| `SSH_PRIVATE_KEY` | `ssh-keygen` above | the workflow |
| `POSTGRES_PASSWORD` | `openssl rand -hex 24` | superuser; only the `db-roles` job uses it |
| `DB_MIGRATOR_PASSWORD`, `DB_FLIGHT_PASSWORD`, `DB_FIDS_PASSWORD`, `DB_SCANNER_PASSWORD`, `DB_TEXTPARSER_PASSWORD` | `openssl rand -hex 24` each | the PostgreSQL roles |
| `RABBITMQ_PASSWORD` | `openssl rand -hex 24` | broker user |
| `TENANCY_ENCRYPTION_KEY` | `openssl rand -base64 32` | decrypts the connection strings in the tenant catalog. **Losing or changing it makes the catalog unreadable: keep a copy.** |
| `SEED_ADMIN_PASSWORD`, `SEED_NORMAL_PASSWORD`, `SEED_READONLY_PASSWORD` | your choice | first users of Flight (all three) and FIDS / Scanner (admin) |
| `SEED_DEVICE_KEY`, `SEED_EXIT_PASSWORD` (optional) | | Scanner seed; empty generates random keys |
| `FLIGHT_JWT_KEY`, `FIDS_JWT_KEY`, `SCANNER_JWT_KEY`, `TEXTPARSER_JWT_KEY` | `openssl rand -hex 32` | token signing, one per service (at least 32 bytes) |
| `FIDS_CLIENT_SECRET`, `SCANNER_CLIENT_SECRET`, `TEXTPARSER_CLIENT_SECRET` | `openssl rand -hex 24` | client apps; the tenant migrations store the hash |
| `GATEWAY_SHARED_SECRET` | `openssl rand -hex 24` | `Gateway__SharedSecret`: sent by the gateway, checked by flight-api, scanner-api and textmessageparser-api |

`GITHUB_TOKEN` (automatic) pushes the images and, during the deployment only, lets the server pull them. In the repository
settings, Actions → General, workflow permissions can stay "read".

## First deploy

1. Add the settings above, then push to `main` (or run the workflow by hand on `main`). The workflow tests, builds and pushes the
   images and deploys; the first run takes the longest (all images are built from scratch).
2. On the server: `docker compose -p aero ps` and `-p aero-scanner ps`. The jobs `db-roles`, `tenant-migrations`,
   `flight-migrations`, `fids-migrations`, `db-grants` (and in B `scanner-migrations`, `textmessageparser-migrations`,
   `db-grants`) are `Exited (0)`; the services are `healthy`.
3. Sign in at Flight Web with user `admin` and `SEED_ADMIN_PASSWORD` for the tenant that
   `src/Tenancy/Aero.Tenant.Migrations/Program.cs` creates (its `airports` list).
4. The packages created by the workflow are private by default and linked to the repository. Nothing else needs doing for the
   server to pull them.

The start order is `db-roles` → `tenant-migrations` → `flight-migrations` → `fids-migrations` → `db-grants` → `flight-api` →
`api-gateway` → `flight-web`, `fids-service` (all through `depends_on: service_completed_successfully / service_healthy`, no
sleeps); then file B: `scanner-migrations` and `textmessageparser-migrations` → `db-grants` → the services.
Every deployment runs the migrations again (they are idempotent). The services show as `healthy` once they answer HTTP; their
`/health` endpoints exist only in the Development environment, so the check asks `/` and accepts any HTTP answer.

## Updating and rolling back

Every push to `main` builds all images with the commit sha as tag and deploys it. `deploy.sh` pulls first, and only then starts
containers: if the pull fails the running stack is untouched. Containers are recreated one service at a time by `up`; the data
volumes are never removed (there is no `down -v` and no `volume prune`).

**Rollback**: Actions → *Build & Deploy* → Run workflow on `main` with `image_tag` = the earlier commit sha. It skips test and
build and deploys that tag (the previous one is in `/opt/aero/deploy/.previous-tag`). Migrations only go forward: an older
image running against a newer schema works only if the newer migrations were additive. If a migration itself broke the data,
restore the backup below.

Aero images (the ones the workflow labels) older than a week that no container uses are pruned after each deployment, so a week of tags can be rolled back to. Other images and all volumes are never pruned.

## Logs

Console logs: `docker compose -p aero logs -f flight-api`; the Docker json-file driver keeps 5 × 10 MB per container.
File logs (`Logging__File__Path`, default `/app/logs`) of all services are in the volume `aero_logs`, one file set per service
(`flight-api-20261218.log`, ...), 30 days; the folder belongs to the app user (`$APP_UID`) of the images:
`docker run --rm -v aero_logs:/l alpine ls -l /l`. The Data Protection keys (cookies, anti-forgery) are in `aero_dataprotection`,
so a deployment does not sign users out.

## PostgreSQL roles

One superuser would let every service read and change every database, and run DDL. Instead there are five roles
(`docs/deploy/postgres-roles.sql`), created by the one-shot service `db-roles` with the passwords from `.env`:

| Role | Used by | Rights |
| --- | --- | --- |
| `sc_aero_migrator` | all `*-migrations`, `db-grants` | `CREATEDB`, not a superuser. Owns the databases `tenant` and `{tenant}_AERO_*` and creates their schemas and tables. |
| `sc_aero_flight` | flight-api | CONNECT to `*_AERO_FLIGHT` (SELECT, INSERT, UPDATE, DELETE on tables, USAGE on sequences) and read-only on the catalog `tenant` |
| `sc_fids_user` | fids-service | the same for `*_AERO_FIDS` |
| `sc_aero_scanner` | scanner-api, data exchange | the same for `*_AERO_SCANNER` |
| `sc_aero_textparser` | textmessageparser-api | the same for `*_AERO_TEXTPARSER` |

A run time role cannot CREATE, DROP, ALTER or TRUNCATE, cannot read the migration history, and cannot even connect to the
database of another service. `docs/deploy/postgres-grants.sql` sets this per database (run by `db-grants` after the migrations);
it also sets default privileges so that tables the migrator creates later reach the role without another run.

**Where each service takes its connection string.** Every service has `ConnectionStrings__tenant`: the catalog database
`tenant`. The catalog (tables `TenantInterfaceSetting`, encrypted with `TENANCY_ENCRYPTION_KEY`) holds the per-tenant strings
`FLIGHT.ConnectionString`, `FIDS.ConnectionString`, `SCANNER.ConnectionString` and `TEXTPARSER.ConnectionString`, pointing to
`{tenantId}_AERO_FLIGHT` and so on. The run time role of a service therefore appears twice: in its own
`ConnectionStrings__tenant` (compose) and in the string stored in the catalog.

**How the catalog gets the restricted roles.** `Aero.Tenant.Migrations` builds the stored strings from the tenant connection string
(which is the migrator's). With `Tenancy__DatabaseUsers__{Flight|Fids|Scanner|TextParser}__Username` and `__Password` (set in
`tenant-migrations` of file A) it writes that role into the stored string of the interface instead. It does so on every run, so
rotating a password is: change the secret, deploy (the roles are updated by `db-roles`, the catalog by the tenant migrations),
and the services restart with the new string.

**How the migrations still run privileged.** `flight-migrations`, `fids-migrations`, `scanner-migrations` and
`textmessageparser-migrations` read the stored string, which now has the restricted role. `Migrator__Username` and
`Migrator__Password` replace the user and password for the migration only (`DatabaseCredentials.ForMigrations`). Without
these settings nothing changes: the AppHost in development keeps using one user.

**A new tenant.** Add it to the `airports` list of `Aero.Tenant.Migrations/Program.cs`, merge, deploy. The tenant migrations store its
catalog rows with the restricted roles in the strings; the flight / fids / scanner / text parser migrations (as migrator)
create `{tenantId}_AERO_FLIGHT`, ...; `db-grants` finds the new databases by their suffix, restricts CONNECT and grants the
roles. No manual SQL. A database that is created and not yet granted cannot be used by the services (they have no rights yet), and
the services wait for `db-grants`.

**Limits to know.** The catalog is readable by every service role and the encryption key is the same for all services, so
a service that is taken over could decrypt the connection strings of the other services. The roles protect against mistakes and
against SQL injection or a code defect in one service, not against code execution in a service. Separate keys per service would need a
code change.

Check what a role can do: `docker compose -p aero exec postgres psql -U postgres -c '\du'` and
`PGPASSWORD=... psql -h postgres -U sc_fids_user -d ZMA_AERO_FLIGHT` (must be refused).

## Backup and restore of the database volume

The data is in the volume `aero_postgres-data` (and the broker's queues in `aero_rabbitmq-data`). Use a logical dump as the
backup (consistent while running), taken as the superuser:

```bash
cd /opt/aero
docker compose -p aero exec -T postgres pg_dumpall -U postgres --clean --if-exists | gzip > /backup/aero-$(date +%F).sql.gz
```

`pg_dumpall` includes the roles (with their password hashes), so the dump is as secret as `.env`: keep it root-only, off the
server too (`scp`/restic/borg), and test a restore. Run it daily from cron, keep a few weeks.

Restore into an empty volume (a new server, or after `docker compose -p aero down` and `docker volume rm aero_postgres-data`
**on purpose**):

```bash
docker compose -p aero up -d postgres
gunzip -c /backup/aero-2026-12-18.sql.gz | docker compose -p aero exec -T postgres psql -U postgres -d postgres
./deploy/deploy.sh     # the migrations and grants find everything in place
```

Also keep `TENANCY_ENCRYPTION_KEY` and the other secrets somewhere safe: the dump holds the encrypted connection strings, not the key.
A cold copy of the volume works as well: stop `postgres`, `docker run --rm -v aero_postgres-data:/d -v /backup:/b alpine tar czf /b/pgdata.tgz -C /d .`, start it again.

## Notes and limits

- The images are built on Linux from a Git checkout (LF line endings). `docker build` from a Windows working copy with CRLF files
  fails the formatting analyzer (IDE0055); use a fresh clone or `git config core.autocrlf input`.
- `src/Scanner/Aero.Scanner.Mobile` (MAUI) is not part of the deployment.
- Actions are referenced by major version tag. Pin them to a commit sha if you want protection against a moved tag.
