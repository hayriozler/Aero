# Deploying Aero

GitHub Actions builds the images, pushes them to `ghcr.io` and runs `docker compose` on your Linux server over SSH.

```
push to main ──► build + push 7 images (tag = commit sha, and latest) ──► deploy (ssh) ──► server
                                                                                      │
              /opt/aero/deploy/docker-compose.yml          Flight + FIDS             ◄┘  ./deploy/deploy.sh
              /opt/aero/deploy/.env                        written by the workflow (mode 600, never committed)
              /opt/aero/docs/deploy/postgres-*             optional PostgreSQL example scripts (not used by the stack)
```

| File | What |
| --- | --- |
| `.github/workflows/deploy.yml` | image build, deploy. Pull requests only build (no push, no deploy). There is no test job. |
| `deploy/docker-compose.yml` | rabbitmq (PostgreSQL is external), tenant / flight / fids migrations, flight-api, api-gateway, flight-web, fids-service |
| `deploy/deploy.sh` | runs on the server: pull, `up`, prune old images |
| `deploy/.env.example` | the names of all settings (no values) |
| `docs/deploy/postgres-one-user.sql` | example SQL that creates the one PostgreSQL user and the empty `tenant` database (run by hand, not by the stack). `postgres-roles.sql`, `postgres-grants.sql`, `postgres-setup.sh` are optional examples for separate roles per service |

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
| `DB_USER` | the one PostgreSQL user of the migrations and all services. **Required, no default.** |

| Secret | Generate with | Used by |
| --- | --- | --- |
| `SSH_PRIVATE_KEY` | `ssh-keygen` above | the workflow |
| `DB_PASSWORD` | `openssl rand -hex 24` | password of `DB_USER` |
| `RABBITMQ_PASSWORD` | `openssl rand -hex 24` | broker user |
| `TENANCY_ENCRYPTION_KEY` | `openssl rand -base64 32` | decrypts the connection strings in the tenant catalog. **Losing or changing it makes the catalog unreadable: keep a copy.** |
| `SEED_ADMIN_PASSWORD`, `SEED_NORMAL_PASSWORD`, `SEED_READONLY_PASSWORD` | your choice | first users of Flight (all three) and FIDS (admin) |
| `FLIGHT_JWT_KEY`, `FIDS_JWT_KEY` | `openssl rand -hex 32` | token signing, one per service (at least 32 bytes) |
| `FIDS_CLIENT_SECRET` | `openssl rand -hex 24` | client apps; the tenant migrations store the hash |
| `GATEWAY_SHARED_SECRET` | `openssl rand -hex 24` | `Gateway__SharedSecret`: sent by the gateway, checked by flight-api |

**RabbitMQ user and password: letters, digits and `- . _ ~` only.** The apps compose file builds
`amqp://user:password@rabbitmq:5672` from them, so characters such as `@ : / % # ? $ * +` or a space break the address
(the apps crash with "Invalid URI: Invalid port specified") or are read wrongly in `.env`. The `Write .env on server` job
checks this and fails with the name of the setting, never the value. Generate a password that always passes:
`openssl rand -hex 24`, or in PowerShell
`$c='abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789'; $b=New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); Set-Clipboard (-join ($b | % { $c[$_ % $c.Length] }))`.
RabbitMQ keeps the user in its data volume and applies `RABBITMQ_USER` / `RABBITMQ_PASSWORD` only when the volume is
created. After changing them, stop the project and remove the volume (`docker compose -p aero -f /opt/aero/docker-compose.apps.yml
--env-file /opt/aero/.env down`, then `docker volume rm aero_rabbitmq-data`) and re-run all jobs.

`GITHUB_TOKEN` (automatic) pushes the images and, during the deployment only, lets the server pull them. In the repository
settings, Actions → General, workflow permissions can stay "read".

## First deploy

1. Prepare your PostgreSQL server (see "External PostgreSQL"), add the settings above, then push to `main` (or run the workflow by hand on `main`). The workflow builds and pushes the
   images and deploys; the first run takes the longest (all images are built from scratch).
2. On the server: `docker compose -p aero ps`. The jobs `tenant-migrations`,
   `flight-migrations`, `fids-migrations` are `Exited (0)`; the services are `healthy`.
3. Sign in at Flight Web with user `admin` and `SEED_ADMIN_PASSWORD` for the tenant that
   `src/Tenancy/Aero.Tenant.Migrations/Program.cs` creates (its `airports` list).
4. The packages created by the workflow are private by default and linked to the repository. Nothing else needs doing for the
   server to pull them.

The start order is `tenant-migrations` → `flight-migrations` → `fids-migrations` → `flight-api` →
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

## External PostgreSQL

The stack has no PostgreSQL container. It uses the server you already run (another compose project, another Docker network).
Nothing in the stack needs the superuser password; `POSTGRES_PASSWORD` does not exist here.

There is **one PostgreSQL user** for the migrations and for every service (variable `DB_USER`, secret `DB_PASSWORD`). The stack
does not create it. What you do on the PostgreSQL side, once:

1. **The user and the empty database `tenant`**, created by hand. Run `docs/deploy/postgres-one-user.sql` as the superuser
   (`psql -v ON_ERROR_STOP=1 -U postgres -d postgres -v db_user=aero -v db_password=... -f docs/deploy/postgres-one-user.sql`),
   or the equivalent:

   ```sql
   CREATE ROLE aero WITH LOGIN CREATEDB NOSUPERUSER PASSWORD '...';
   CREATE DATABASE tenant OWNER aero;
   ```

   `DB_USER` is that name and `DB_PASSWORD` its password. `CREATEDB` is required: the tenant migrations create the per-tenant
   databases (`{tenantId}_AERO_FLIGHT`, `{tenantId}_AERO_FIDS`), which are then owned by the same user. No superuser is needed.
2. **`pg_hba.conf`** must let the user in from the subnet of `POSTGRES_NETWORK`, with `scram-sha-256`, for example
   (`docker network inspect <network> --format '{{(index .IPAM.Config 0).Subnet}}'` gives the subnet):

   ```
   host  all  aero  172.20.0.0/16  scram-sha-256
   ```

   then `SELECT pg_reload_conf();`. `listen_addresses` must include the container address (`'*'` in the official image).
3. **Network.** The containers of this stack join the existing network `POSTGRES_NETWORK` (declared `external`; it must exist
   before the deploy, the stack never creates or removes it). So the PostgreSQL container must be attached to that network;
   if it is on another network, either set `POSTGRES_NETWORK` to the network it is on, or connect it
   (`docker network connect <network> <container>`) and use `POSTGRES_HOST` = its name there.

Test from the server (a throwaway container; psql asks for the password and stops after one query):

```bash
docker run --rm -it --network "$POSTGRES_NETWORK" postgres:17 \
  psql "host=$POSTGRES_HOST port=${POSTGRES_PORT:-5432} dbname=tenant user=$DB_USER" -c 'select current_user, current_database()'
```

A refusal "no pg_hba.conf entry" means step 2, a timeout or "could not translate host name" means step 3.

## PostgreSQL user

**Where each service takes its connection string.** Every service and migration has `ConnectionStrings__tenant`: the catalog
database `tenant`, with `DB_USER` and `DB_PASSWORD`. The catalog (tables `TenantInterfaceSetting`, encrypted with
`TENANCY_ENCRYPTION_KEY`) holds the per-tenant strings `FLIGHT.ConnectionString` and `FIDS.ConnectionString` (and, unused here,
`SCANNER` and `TEXTPARSER` ones), pointing to `{tenantId}_AERO_FLIGHT` and so on.

**How the catalog gets the user.** `Aero.Tenant.Migrations` builds each stored string from its own `ConnectionStrings__tenant`
(host, port, user, password) and only replaces the database name. The compose file sets no `Tenancy__DatabaseUsers__*` and no
`Migrator__*` setting, so the stored strings carry `DB_USER` / `DB_PASSWORD` and the flight / fids migrations and services
connect with that user (`DatabaseCredentials` changes nothing while those settings are empty). The AppHost in development can still use
separate roles through those settings.

**Changing the password.** Change it in PostgreSQL (`ALTER ROLE ... PASSWORD`), change the secret `DB_PASSWORD`, deploy. The tenant
migrations rewrite the stored strings on every run and the services restart with the new password.

**Limits to know.** The user owns every database and can read and change all of them, and a service that is taken over could
read the catalog and decrypt the other connection strings with the shared `TENANCY_ENCRYPTION_KEY`. If you want a restricted role per service
later, `docs/deploy/postgres-roles.sql`, `postgres-grants.sql` and `postgres-setup.sh` are examples; the compose file would need the
`Migrator__*` and `Tenancy__DatabaseUsers__*` settings (see `DatabaseCredentials.cs`).

## Quick Cloudflare tunnels (testing)

Only Flight Web (18081) and FIDS Web (18082) are meant to be reachable from outside; the gateway (18080) and the APIs stay private on `127.0.0.1`. To reach the two web apps without a
reverse proxy, `docs/deploy/cloudflare-tunnels.sh` starts one Cloudflare quick tunnel per web app. It needs no account, no login
and no service; every tunnel gets a random `https://....trycloudflare.com` address that changes at each start. For testing, not
for production (for a fixed hostname use a named tunnel with a token from the Cloudflare dashboard).

1. Copy the script to the server (it must have LF line endings; if a Windows copy fails with `\r`, run `sed -i 's/\r$//' cloudflare-tunnels.sh`):
   `scp docs/deploy/cloudflare-tunnels.sh <user>@<server>:~/`
2. Install the `cloudflared` binary once. It is downloaded into `~/aero-tunnels` (override with `TUNNEL_DIR`); nothing else is installed:
   `sh cloudflare-tunnels.sh install`
3. Start the two tunnels (in the background) and print the addresses:
   `sh cloudflare-tunnels.sh start`
4. Later: `sh cloudflare-tunnels.sh urls` (addresses), `status`, and `stop` (stops only the tunnels this script started).

Other ports: set `FLIGHTWEB_PORT` and `FIDSWEB_PORT` for the command, for example
`FLIGHTWEB_PORT=18091 sh cloudflare-tunnels.sh start`. The tunnels stop when the server restarts; start them again.
A single tunnel by hand: `~/aero-tunnels/cloudflared tunnel --url http://127.0.0.1:18081`.

## Backup

The PostgreSQL data belongs to your server, so its backup is yours too (for example `pg_dumpall` there, which includes the roles).
This stack only has the volumes `aero_rabbitmq-data`, `aero_logs` and `aero_dataprotection`. Also keep `TENANCY_ENCRYPTION_KEY` and
the other secrets somewhere safe: the databases hold the encrypted connection strings, not the key.

## Notes and limits

- The images are built on Linux from a Git checkout (LF line endings). `docker build` from a Windows working copy with CRLF files
  fails the formatting analyzer (IDE0055); use a fresh clone or `git config core.autocrlf input`.
- The Scanner and Text Message Parser projects (their Dockerfiles stay in the repository) are not built, deployed or tested by the workflow; the compose file has no service, role or secret for them. `Aero.Tenant.Migrations` still writes their catalog rows (with the same user, since no `Tenancy__DatabaseUsers__Scanner` / `TextParser` is set) and creates a client app only for a secret that is set, so a deployment without the Scanner values works. To deploy them again, restore `deploy/docker-compose.scanner.yml` and the removed settings from git history.
- Actions are referenced by major version tag. Pin them to a commit sha if you want protection against a moved tag.
