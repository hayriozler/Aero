# Logging to files

`flight-api`, `flight-web`, `fids-web` and `api-gateway` write their logs to rolling files, next to the console and
OpenTelemetry (Aspire dashboard) logs, which are unchanged. It is one call in each `Program.cs`:

```csharp
builder.AddServiceDefaults();
builder.AddAeroFileLogging("flight-api");   // the name is the file name prefix
...
app.LogAeroLifetime();          // start, stop, exceptions nobody caught
app.UseAeroRequestLogging();    // one line per request (the gateway has its own request line)
```

The code is in `src/Aspire/Aero.ServiceDefaults` (`FileLogging.cs`, `RequestLogging.cs`, `HttpFailureLoggingHandler.cs`).
The Scanner and the Text Message Parser do not call it yet; add the same line to turn it on for them.

## Files

One file set per service, one file per day, and a new file when a day's file reaches the size cap:

```
flight-api-20261218.log
flight-api-20261218_001.log      the cap was reached; _002, _003 follow
flight-web-20261218.log   fids-web-20261218.log   gateway-20261218.log
```

Files older than the retention are deleted when the service starts and when it rolls to a new file.

## Format

Compact JSON, one event per line (Serilog `RenderedCompactJsonFormatter`). Seq reads it as it is; for Elastic or Loki use a
JSON decoder (Filebeat `decode_json_fields`, Promtail `json` stage). Time is UTC with a `Z` offset.

| Field | Meaning |
|---|---|
| `@t` | time, ISO 8601, UTC (`2026-12-18T15:20:49.5665490Z`) |
| `@l` | level; left out for Information |
| `@m` | the message with its values (strings are in quotes) |
| `@x` | the exception with stack trace |
| `@tr`, `@sp` | trace id and span id (the same ids as in the Aspire dashboard and across services) |
| `Service` | `flight-api`, `flight-web`, `fids-web`, `gateway` |
| `TenantId` | the tenant, on every line written inside a tenant scope (`BeginTenantScope`) and on request lines |
| `RequestId`, `RequestPath` | the ASP.NET Core request, on lines written while a request runs |
| `SourceContext` | the logger category |

## Settings

Normal configuration, so every key is also an environment variable with `__` for `:`.

| Key | Default | |
|---|---|---|
| `Logging:File:Enabled` | `true` | `false` turns the file log off |
| `Logging:File:Path` | `logs` | folder; a relative path starts at the content root (`/app/logs` in a container, the project folder with `dotnet run`) |
| `Logging:File:RetentionDays` | `30` | |
| `Logging:File:MaxFileSizeMb` | `100` | per file |
| `Logging:LogLevel:*` | | levels, as for every logger |
| `Logging:File:LogLevel:*` | | levels only for the file, they win over `Logging:LogLevel` |

The file log starts from `Warning` for `Microsoft.AspNetCore`, `Microsoft.EntityFrameworkCore` and
`System.Net.Http.HttpClient` (SQL text and every outgoing call at Information would flood it; the console and the Aspire
dashboard keep what `Logging:LogLevel` says). To see SQL in the file: `Logging__File__LogLevel__Microsoft.EntityFrameworkCore=Information`.
Keep `Microsoft.AspNetCore.Hosting.Diagnostics` at Warning: at Information it writes the query string of every request.

A folder that cannot be written is reported once on stderr (`File logging is off: cannot write to '/app/logs' ...`) and the
service runs on with console and OpenTelemetry logs. A write error later is reported on stderr too and never reaches the request.

## What is and is not logged

Logged: start and stop, exceptions nobody caught (Critical) and unhandled request exceptions (Error), one line per request
(`HTTP "POST" "/login" responded 302 in 43 ms`: method, path, status, duration; 5xx at Warning; health checks and Blazor
framework files are left out), failed logins (user name and tenant, as `Warning`), failed client-token requests (client id),
inbox and RabbitMQ handling failures (the error type and stack, not the exception message, which can quote the payload),
and calls to other services that fail (`Aero.Http.Client`: no answer, 5xx, 401, 403, 429, with host and path).

Never logged: passwords, tokens, the JWT key, client secrets, connection strings, request or form bodies, headers, cookies,
query strings, RabbitMQ payloads. Do not add such values to a log statement, and do not put secrets in a route. There is a test for
the login form and the `Authorization` header (`tests/Aero.Flight.Tests/FileLoggingTests.cs`).

## Containers

The images run as the non-root user `$APP_UID` (1654 in the .NET images). The service must be able to write the log
folder, `/app/logs` by default. `/app` belongs to root, and **a new named volume or a new host folder is owned by root as
well**, so mounting it alone is not enough: the service prints the `File logging is off` line and logs only to the console.
Give the folder to the user first.

```yaml
# docker-compose snippet; the services and their other settings are as in the existing compose file
services:
  log-permissions:                    # runs once as root, then exits
    image: mcr.microsoft.com/dotnet/aspnet:11.0
    user: "0"
    entrypoint: ["chown", "-R", "1654:1654", "/logs"]
    volumes:
      - aero-logs:/logs

  flight-api:
    depends_on:
      log-permissions: { condition: service_completed_successfully }
    environment:
      Logging__File__Path: /app/logs
      Logging__File__RetentionDays: "30"
      Logging__File__MaxFileSizeMb: "100"
    volumes:
      - aero-logs:/app/logs

  flight-web:
    depends_on:
      log-permissions: { condition: service_completed_successfully }
    environment:
      Logging__File__Path: /app/logs
    volumes:
      - aero-logs:/app/logs

  fids-web:
    depends_on:
      log-permissions: { condition: service_completed_successfully }
    environment:
      Logging__File__Path: /app/logs
    volumes:
      - aero-logs:/app/logs

volumes:
  aero-logs:
```

One volume can be shared: the file names differ per service. Read the files from the host with
`docker run --rm -v aero-logs:/logs mcr.microsoft.com/dotnet/aspnet:11.0 tail -n 20 /logs/flight-api-20261218.log`.

With a host folder instead of a volume (`./logs:/app/logs`), run `sudo chown 1654:1654 ./logs` once on the host.
In Kubernetes use `securityContext.fsGroup: 1654` on the pod.
If two replicas share one folder the files are shared too (they write the same file safely), but size rolling and retention
then run in each replica; give each replica its own folder if that matters.

## Development

Without any setting the files are in `logs/` under each project (`src/Flight/Aero.Flight.Api/logs`); `*.log` is ignored by git.
The Aspire dashboard still shows the structured logs. Set `Logging__File__Path` to put all services in one folder.
