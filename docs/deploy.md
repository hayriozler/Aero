# Deploying Aero

GitHub Actions builds the images, pushes them to `ghcr.io` and runs `docker compose` on your Linux server over SSH.

```
push to main ──► build + push 7 images (tag = commit sha, and latest) ──► deploy (ssh) ──► server
                                                                                      │
              /opt/aero/deploy/docker-compose.yml          Flight + FIDS             ◄┘  ./deploy/deploy.sh
              /opt/aero/deploy/.env                        written by the workflow (mode 600, never committed)
              /opt/aero/docs/deploy/postgres-*             PostgreSQL role scripts that the compose files mount
```

| File | What |
| --- | --- |
| `.github/workflows/deploy.yml` | image build, deploy. Pull requests only build (no push, no deploy). There is no test job. |
| `deploy/docker-compose.yml` | rabbitmq (PostgreSQL is external), tenant / flight / fids migrations, `db-grants`, flight-api, api-gateway, flight-web, fids-service |
| `deploy/deploy.sh` | runs on the server: pull, `up`, prune old images |
| `deploy/.env.example` | the names of all settings (no values) |
| `docs/deploy/postgres-roles.sql`, `postgres-setup.sh` | optional manual scripts to create the roles (not run by the stack); `postgres-grants.sql` is run by `db-grants` |

Published ports (bound to `127.0.0.1` unless `BIND_ADDRESS` says otherwise): the gateway `8080`, Flight Web `8081`,
FIDS `8082`. **Nothing else is published**: not flight-api or rabbitmq. The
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
| `BIND_ADDRESS`, `GATEWAY_PORT`, `FLIGHT_WEB_PORT`, `FIDS_WEB_PORT`, `RABBITMQ_USER` (optional) | defaults `127.0.0.1`, 8080, 8081, 8082, `aero` |
| `POSTGRES_HOST` | name or address of your PostgreSQL server as seen from the Docker network `POSTGRES_NETWORK` (usually the container name). **Required.** |
| `POSTGRES_NETWORK` | name of the existing Docker network the PostgreSQL container is attached to (`docker network ls`). **Required.** |
| `POSTGRES_PORT` (optional) | default 5432 |

| Secret | Generate with | Used by |
| --- | --- | --- |
| `SSH_PRIVATE_KEY` | `ssh-keygen` above | the workflow |
| `DB_MIGRATOR_PASSWORD`, `DB_FLIGHT_PASSWORD`, `DB_FIDS_PASSWORD` | `openssl rand -hex 24` each | the PostgreSQL roles |
| `RABBITMQ_PASSWORD` | `openssl rand -hex 24` | broker user |
| `TENANCY_ENCRYPTION_KEY` | `openssl rand -base64 32` | decrypts the connection strings in the tenant catalog. **Losing or changing it makes the catalog unreadable: keep a copy.** |
| `SEED_ADMIN_PASSWORD`, `SEED_NORMAL_PASSWORD`, `SEED_READONLY_PASSWORD` | your choice | first users of Flight (all three) and FIDS (admin) |
| `FLIGHT_JWT_KEY`, `FIDS_JWT_KEY` | `openssl rand -hex 32` | token signing, one per service (at least 32 bytes) |
| `FIDS_CLIENT_SECRET` | `openssl rand -hex 24` | client apps; the tenant migrations store the hash |
| `GATEWAY_SHARED_SECRET` | `openssl rand -hex 24` | `Gateway__SharedSecret`: sent by the gateway, checked by flight-api |

`GITHUB_TOKEN` (automatic) pushes the images and, during the deployment only, lets the server pull them. In the repository
settings, Actions → General, workflow permissions can stay "read".

## First deploy

1. Prepare your PostgreSQL server (see "External PostgreSQL"), add the settings above, then push to `main` (or run the workflow by hand on `main`). The workflow builds and pushes the
   images and deploys; the first run takes the longest (all images are built from scratch).
2. On the server: `docker compose -p aero ps`. The jobs `tenant-migrations`,
   `flight-migrations`, `fids-migrations`, `db-grants` are `Exited (0)`; the services are `healthy`.
3. Sign in at Flight Web with user `admin` and `SEED_ADMIN_PASSWORD` for the tenant that
   `src/Tenancy/Aero.Tenant.Migrations/Program.cs` creates (its `airports` list).
4. The packages created by the workflow are private by default and linked to the repository. Nothing else needs doing for the
   server to pull them.

The start order is `tenant-migrations` → `flight-migrations` → `fids-migrations` → `db-grants` → `flight-api` →
`api-gateway` → `flight-web`, `fids-service` (all through `depends_on: service_completed_successfully / service_healthy`, no
sleeps).
Every deployment runs the migrations again (they are idempotent). The services show as `healthy` once they answer HTTP; their
`/health` endpoints exist only in the Development environment, so the check asks `/` and accepts any HTTP answer.

## Updating and rolling back

Every push to `main` builds all images with the commit sha as tag and deploys it. `deploy.sh` pulls first, and only then starts
containers: if the pull fails the running stack is untouched. Containers are recreated one service at a time by `up`; the data
volumes are never removed (there is no `down -v` and no `volume prune`).

**Rollback**: Actions → *Build & Deploy* → Run workflow on `main` with `image_tag` = the earlier commit sha. It skips the
image build and deploys that tag (the previous one is in `/opt/aero/deploy/.previous-tag`). Migrations only go forward: an older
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

## External PostgreSQL

The stack has no PostgreSQL container. It uses the server you already run (another compose project, another Docker network).
Nothing in the stack needs the superuser password; `POSTGRES_PASSWORD` does not exist here.

What you do on the PostgreSQL side, once:

1. **Roles.** Run `docs/deploy/postgres-roles.sql` as the superuser (see the header of the file, or `postgres-setup.sh roles`
   with `PGHOST`, `POSTGRES_PASSWORD`, `MIGRATOR_PASSWORD`, `FLIGHT_DB_PASSWORD`, `FIDS_DB_PASSWORD`). The three passwords are the
   secrets `DB_MIGRATOR_PASSWORD`, `DB_FLIGHT_PASSWORD`, `DB_FIDS_PASSWORD`.
2. **Database `tenant`**, empty and owned by the migrator: `CREATE DATABASE tenant OWNER sc_aero_migrator;` (the roles script
   does this too). The tenant migrations need only `DB_MIGRATOR_PASSWORD`: they connect as `sc_aero_migrator` to `tenant`, and
   the migrator creates the tenant databases (`CREATEDB`).
3. **`pg_hba.conf`** must let the roles in from the subnet of `POSTGRES_NETWORK`, with `scram-sha-256`, for example
   (`docker network inspect <network> --format '{{(index .IPAM.Config 0).Subnet}}'` gives the subnet):

   ```
   host  all  sc_aero_migrator,sc_aero_flight,sc_fids_user  172.20.0.0/16  scram-sha-256
   ```

   then `SELECT pg_reload_conf();`. `listen_addresses` must include the container address (`'*'` in the official image).
4. **Network.** The containers of this stack join the existing network `POSTGRES_NETWORK` (declared `external`; it must exist
   before the deploy, the stack never creates or removes it). So the PostgreSQL container must be attached to that network;
   if it is on another network, either set `POSTGRES_NETWORK` to the network it is on, or connect it
   (`docker network connect <network> <container>`) and use `POSTGRES_HOST` = its name there.

`POSTGRES_HOST` is also written into the connection strings that the tenant migrations store in the catalog, so it must resolve
from every service that reads the catalog (it does: they all join `POSTGRES_NETWORK`).

Test from the server (a throwaway container, no secret on the command line history: it asks nothing and stops after one query):

```bash
docker run --rm -it --network "$POSTGRES_NETWORK" postgres:17 \
  psql "host=$POSTGRES_HOST port=${POSTGRES_PORT:-5432} dbname=tenant user=sc_aero_migrator" -c 'select current_user, current_database()'
```

(psql asks for the password.) A refusal "no pg_hba.conf entry" means step 3, a timeout or "could not translate host name" means step 4.

## PostgreSQL roles

One superuser would let every service read and change every database, and run DDL. Instead there are three roles
created **by hand** before the first deploy, with the passwords of the secrets `DB_MIGRATOR_PASSWORD`, `DB_FLIGHT_PASSWORD` and `DB_FIDS_PASSWORD`. `docs/deploy/postgres-roles.sql` is an optional script that does it, including the empty database `tenant` owned by the migrator. The stack itself does not create roles:

| Role | Used by | Rights |
| --- | --- | --- |
| `sc_aero_migrator` | all `*-migrations`, `db-grants` | `CREATEDB`, not a superuser. Owns the databases `tenant` and `{tenant}_AERO_*` and creates their schemas and tables. |
| `sc_aero_flight` | flight-api | CONNECT to `*_AERO_FLIGHT` (SELECT, INSERT, UPDATE, DELETE on tables, USAGE on sequences) and read-only on the catalog `tenant` |
| `sc_fids_user` | fids-service | the same for `*_AERO_FIDS` |

A run time role cannot CREATE, DROP, ALTER or TRUNCATE, cannot read the migration history, and cannot even connect to the
database of another service. `docs/deploy/postgres-grants.sql` sets this per database (run by `db-grants` after the migrations);
it also sets default privileges so that tables the migrator creates later reach the role without another run.

**Where each service takes its connection string.** Every service has `ConnectionStrings__tenant`: the catalog database
`tenant`. The catalog (tables `TenantInterfaceSetting`, encrypted with `TENANCY_ENCRYPTION_KEY`) holds the per-tenant strings
`FLIGHT.ConnectionString` and `FIDS.ConnectionString` (and, unused here, `SCANNER` and `TEXTPARSER` ones), pointing to
`{tenantId}_AERO_FLIGHT` and so on. The run time role of a service therefore appears twice: in its own
`ConnectionStrings__tenant` (compose) and in the string stored in the catalog.

**How the catalog gets the restricted roles.** `Aero.Tenant.Migrations` builds the stored strings from the tenant connection string
(which is the migrator's). With `Tenancy__DatabaseUsers__{Flight|Fids}__Username` and `__Password` (set in
`tenant-migrations`) it writes that role into the stored string of the interface instead. It does so on every run, so
rotating a password is: change the role password in PostgreSQL by hand, change the secret, deploy (the catalog is updated by the tenant migrations),
and the services restart with the new string.

**How the migrations still run privileged.** `flight-migrations` and `fids-migrations`
read the stored string, which now has the restricted role. `Migrator__Username` and
`Migrator__Password` replace the user and password for the migration only (`DatabaseCredentials.ForMigrations`). Without
these settings nothing changes: the AppHost in development keeps using one user.

**A new tenant.** Add it to the `airports` list of `Aero.Tenant.Migrations/Program.cs`, merge, deploy. The tenant migrations store its
catalog rows with the restricted roles in the strings; the flight / fids migrations (as migrator)
create `{tenantId}_AERO_FLIGHT`, ...; `db-grants` finds the new databases by their suffix, restricts CONNECT and grants the
roles. No manual SQL. A database that is created and not yet granted cannot be used by the services (they have no rights yet), and
the services wait for `db-grants`.

**Limits to know.** The catalog is readable by every service role and the encryption key is the same for all services, so
a service that is taken over could decrypt the connection strings of the other services. The roles protect against mistakes and
against SQL injection or a code defect in one service, not against code execution in a service. Separate keys per service would need a
code change.

Check what a role can do: `psql -h "$POSTGRES_HOST" -U postgres -c '\du'` against your server and
`PGPASSWORD=... psql -h "$POSTGRES_HOST" -U sc_fids_user -d ZMA_AERO_FLIGHT` (must be refused).

## Backup

The PostgreSQL data belongs to your server, so its backup is yours too (for example `pg_dumpall` there, which includes the roles).
This stack only has the volumes `aero_rabbitmq-data`, `aero_logs` and `aero_dataprotection`. Also keep `TENANCY_ENCRYPTION_KEY` and
the other secrets somewhere safe: the databases hold the encrypted connection strings, not the key.

## Notes and limits

- The images are built on Linux from a Git checkout (LF line endings). `docker build` from a Windows working copy with CRLF files
  fails the formatting analyzer (IDE0055); use a fresh clone or `git config core.autocrlf input`.
- The Scanner and Text Message Parser projects (their Dockerfiles stay in the repository) are not built, deployed or tested by the workflow; the compose file has no service, role or secret for them. `Aero.Tenant.Migrations` still writes their catalog rows (with the migrator role, since no `Tenancy__DatabaseUsers__Scanner` / `TextParser` is set) and creates a client app only for a secret that is set, so a deployment without the Scanner values works. To deploy them again, restore `deploy/docker-compose.scanner.yml` and the removed settings from git history.
- Actions are referenced by major version tag. Pin them to a commit sha if you want protection against a moved tag.
