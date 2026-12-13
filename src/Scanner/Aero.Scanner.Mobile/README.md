# Aero.Scanner.Mobile

.NET MAUI handheld terminal (HHT) app for baggage handling agents. Android only, portrait only.
It talks to the Scanner API through the gateway.

## Status

Working (against the Scanner API through the gateway):

- Device sign-in, token renewal with one replay on 401, exit password checked on the server.
- Main menu with 15 tiles, Turkish/English strings (`Localization/Strings.cs`).
- Departure and arrival flight lists. A tap opens the flight menu.
- Flight menu: vehicles (tap to update), add vehicle, baggage load, departure unload, arrival unload, force load with a reason
  from the `FORCE_REASON.*` settings. These use `/api/departure/bags/*` and `/api/arrival/bags/*`.
- Bag, bag activation, passenger and device queries.

Not built yet (see Roadmap): ULD screens, departure flight report, connection baggage query (`ConnectionBaggagePage`
and `StatusPage` are stubs), more languages, barcode scanner integration, offline queue. `/api/scans` and the
reconciliation endpoints are still commented out in the API; the load and unload screens do not need them.

## Layout

```
Config/        AppConfig (appsettings.json, embedded resource) and its validation
Services/      DeviceAuth, AuthHandler, ApiClient, ApiResult
ViewModels/    BaseViewModel, MainMenuViewModel, MainMenuPageViewModel, MenuItemViewModel
Pages/         one page per menu screen, most are a GridPage over a GridViewModel; StubPage is the placeholder
Controls/      DataGrid, GridColumn, FlightCardView, MenuKeyboard
Localization/  Strings (en/tr)
Platforms/Android/  MainActivity (portrait, immersive), MainApplication
```

`MauiProgram.cs` wires dependency injection. The app references `Aero.Scanner.Contracts` only. It must not
reference Domain, Application or Infrastructure projects.

## Configuration

`appsettings.json` is embedded in the app. A missing `HhtName`, `Tenant` or `GatewayUrl` shows a red
"Configuration Error" screen at start-up.

```json
{
  "HhtName": "HHT-CELEBI-01",
  "Tenant": "AYT",
  "GatewayUrl": "http://10.0.2.2:5111",
  "Language": "tr"
}
```

| Key | Meaning |
|---|---|
| `HhtName` | Device id. Must match a row in the `HandheldTerminals` table (see Test data). |
| `Tenant` | Airport id, e.g. `AYT`. Sent as `X-Tenant-Id` on sign-in, refresh and sign-out. |
| `GatewayUrl` | Gateway base URL. In the Android emulator the host machine is `10.0.2.2`. |
| `Language` | `tr` or `en`. |

The gateway port comes from `src/Gateway/Aero.Gateway/Properties/launchSettings.json` (`http` profile,
`5111`). If Aspire starts it on another port, change `GatewayUrl`.

Debug builds allow plain `http` (`UsesCleartextTraffic` in `MainApplication.cs`). Release builds are https only.

## How the API finds the tenant

The Scanner API pins every request to one tenant database (`ScannerTenantMiddleware`):

- Signed-in calls: the `tenant` claim in the access token.
- `/api/auth/device-token`: the `X-Tenant-Id` header. The app adds it to its auth HTTP client
  from `Tenant`. Without it the call returns 400.
- An unknown or inactive tenant returns 404. Requests then fail with "tenant not found".

The tenant's `ScannerConnectionString` setting then decides which Scanner database the request uses.

## Device authentication

There is no user sign-in. The handheld authenticates as a device:

- `POST {GatewayUrl}/api/auth/device-token` with `{ deviceId, deviceKey }` (`deviceId` is `HhtName`). The API (`DeviceTokenEndpoints`)
  checks the key against the stored hash and that the device is registered and assigned to a
  company, then returns a short-lived token carrying that company, so every query is scoped like a user of that company.
- `DeviceKey` is one key for all handhelds of the tenant: the `DeviceKey` setting in the Scanner settings table (stored hashed, never returned by the settings API; writing the setting hashes it). The seed creates it from `Seed:DeviceKey` (AppHost passes the value of `appsettings.device.local.json`) or generates one and logs it once. The plain key goes in `appsettings.device.local.json` (git-ignored, embedded when present), never in `appsettings.json`.
- `DeviceAuth` keeps the token in memory. `AuthHandler` adds it and, on a 401, asks for a new one and replays the request once.
- The only password is the exit password, asked in a small dialog when leaving the app. It is the `ExitPassword` setting in the
  Scanner settings table (stored hashed, never returned by the settings API; writing the setting hashes it). The app sends the typed
  password to `POST /api/hht/exit-check` and quits only on success; nothing is kept in the app.

## Troubleshooting

| Symptom | Cause and fix |
|---|---|
| Crash: `No view found for id ... jumpCut` | Stale install or resources after fast deployment. `adb uninstall com.aero.scanner.mobile`, delete `obj` and `bin`, deploy again. |
| Crash: `StaticResource not found for key X` | `Styles.xaml` is the MAUI template and uses its colour keys. Every key it references must exist in `Resources/Styles/Colors.xaml`. |
| Red "Configuration Error" screen | `HhtName`, `Tenant`, `GatewayUrl` or `DeviceKey` is empty. |
| "Cannot reach the server" | Aspire is not running, wrong port, or `GatewayUrl` is not `10.0.2.2` in the emulator. |
| "Unknown airport" | `Tenant` does not match a tenant id (`AYT`, `SAW`) in the tenant catalog, or the tenant is inactive. |
| "Device not registered / not assigned" | Register the device (its `DeviceId` equals `HhtName`) and assign it to a company; check `DeviceKey` matches the `DeviceKey` setting of the tenant. |
| Content looks rotated in the emulator | The app is portrait only. Keep the emulator in portrait. |
| Build fails on `.exe` copy | A running instance locks the file. Stop it, then build again. |

## Build rules

- Warnings are errors; code style is enforced in the build (`Directory.Build.props`). Private fields and
  constants are `_camelCase`, unused usings fail the build.
- `dotnet build Aero.slnx` must finish with 0 errors and 0 warnings.
- The project is not built by CI (it needs the Android workload).

## Open issues

- `GatewayUrl`, `Tenant` and `HhtName` are baked into the build. A real rollout needs a way to set them per device.
- No tests cover the mobile project (Android-only target); `DeviceAuth` token renewal and the 401 replay is untested.
- Not covered by `tests/Aero.Architecture.Tests`.

## Roadmap (issue #5, in this order)

1. [x] Review departure flight list, load, unload and force load (see Review notes).
2. [x] ULD (called vehicle in the app): add to flight, update by tapping a row in the vehicle list. Container types, classes and statuses load once at start-up (`Services/ContainerLookups`) and are retried by the screen if that failed.
3. [ ] Departure flight report.
4. [ ] Connection flight query.
5. [ ] Multilanguage clean-up (all new strings in `Strings.cs`, language choice).
6. [ ] Barcode scanner integration, offline behaviour.

## Review notes

- Load, unload and force load search by tag (scoped to the picked flight), then post to `/{id}/load|unload|force-load`.
  The API re-checks the bag state (`CanLoad`, `CanUnload`, `CanForceLoad`) and returns 409 with the reason.
- Load, unload and force load post the flight the operator picked (`FlightId`). The API answers 409 when the bag belongs to
  another flight. `FlightId` is required for force load (400 without it) and checked when sent for load and unload.
- Each of these posts carries a `ScanId` (`Services/PendingScans`). The same button on the same bag, with the same flight and
  reason, sends the same id until the API answers with success, so an action whose answer was lost is not applied twice. The
  API then answers with the bag as it is now; if that is no longer the state the action leads to, the app says so instead of
  confirming. The ids are kept in memory only; there is no offline queue.
