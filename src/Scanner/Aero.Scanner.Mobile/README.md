# Aero.Scanner.Mobile

.NET MAUI handheld terminal (HHT) app for baggage handling agents. Android only, portrait only.
It talks to the Scanner API through the gateway.

## Status

Working:

- Sign-in (username/password), stored session, silent token refresh, sign-out.
- Main menu with 15 tiles, exit password, Turkish/English strings.
- API client that returns errors instead of swallowing them.

Not built yet: every menu screen is a `StubPage` ("under development"). There is no barcode scanner
integration, no offline queue, and the Scanner API has no `/api/scans` or reconciliation endpoints yet
(they are commented out in `ScanEndpoints.cs` and `ReconciliationEndpoints.cs`).

## Layout

```
Config/        AppConfig (appsettings.json, embedded resource) and its validation
Services/      TokenStore, AuthService, AuthHandler, ApiClient, ApiResult
ViewModels/    BaseViewModel, LoginViewModel, MainMenuViewModel, MainMenuPageViewModel, MenuItemViewModel
Pages/         LoginPage, MainMenuPage, StubPage and the 15 stub screens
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
  "ExitPassword": "1234",
  "Language": "tr"
}
```

| Key | Meaning |
|---|---|
| `HhtName` | Device id. Must match a row in the `HandheldTerminals` table (see Test data). |
| `Tenant` | Airport id, e.g. `AYT`. Sent as `X-Tenant-Id` on sign-in, refresh and sign-out. |
| `GatewayUrl` | Gateway base URL. In the Android emulator the host machine is `10.0.2.2`. |
| `ExitPassword` | Password asked before the app quits. Plain text for now; see Open issues. |
| `Language` | `tr` or `en`. |

The gateway port comes from `src/Gateway/Aero.Gateway/Properties/launchSettings.json` (`http` profile,
`5111`). If Aspire starts it on another port, change `GatewayUrl`.

Debug builds allow plain `http` (`UsesCleartextTraffic` in `MainApplication.cs`). Release builds are https only.

## How the API finds the tenant

The Scanner API pins every request to one tenant database (`ScannerTenantMiddleware`):

- Signed-in calls: the `tenant` claim in the access token.
- `/api/auth/login`, `/refresh`, `/logout`: the `X-Tenant-Id` header. The app adds it to its auth HTTP client
  from `Tenant`. Login and refresh without it return 400.
- An unknown or inactive tenant returns 404. The login screen shows "tenant not found".

The tenant's `ScannerConnectionString` setting then decides which Scanner database the request uses.

## Sign-in and session

- `POST {GatewayUrl}/api/auth/login` with `{ username, password }`. The response is wrapped in `ApiResponse<LoginResponse>`.
- Tokens are kept in `SecureStorage` (Android Keystore).
- `AuthHandler` adds the bearer token. On a 401 it refreshes once and replays the request. Refresh runs
  one at a time because refresh tokens are single use.
- If the refresh token is rejected, `SessionEnded` fires and the app returns to the login page.
- A network failure while refreshing keeps the session, so an offline device can still open the menu.
- Start-up: a stored, still valid session goes straight to the main menu.

## Test data

Created by `Aero.Scanner.Migrations` (`DataSeedService`) for every tenant, **only when `Seed:AdminPassword`
is configured**. The AppHost passes it as the `seed-admin-password` parameter. All accounts share that password.
Existing accounts are skipped, so changing the password later does not change them.

| Username | Role | Company |
|---|---|---|
| `admin` | Admin | APT (airport operator) |
| `ramCelebiSuperVisor` | RAM Supervisor | CELEBI |
| `ramTgsSuperVisor` | RAM Supervisor | TGS |
| `agentCelebi` | Baggage Agent | CELEBI |
| `agentTgs` | Baggage Agent | TGS |

Handhelds: three per handling company, assigned to it (`AssignedCompanyCode` set):
`HHT-CELEBI-01..03`, `HHT-TGS-01..03`, `HHT-HAVAS-01..03`. To test as TGS, set `HhtName` to `HHT-TGS-01` and sign
in as `agentTgs`. Sign-in does not check the `HandheldTerminals` table yet.

## Running it

Backend first (the login screen needs the gateway):

```powershell
dotnet run --project src/Aspire/Aero.AppHost
```

Emulator (skip if it is already running):

```powershell
& "C:\Program Files (x86)\Android\android-sdk\emulator\emulator.exe" -avd pixel_7_-_api_34
& "C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe" devices   # expect: emulator-5554  device
```

Build, install and start the app:

```powershell
dotnet build src/Scanner/Aero.Scanner.Mobile -f net11.0-android -t:Run
```

With several devices attached add `-p:AdbTarget="-s emulator-5554"`.
In Visual Studio: pick `Aero.Scanner.Mobile` and `Pixel 7 - API 34`, then F5.

Log:

```powershell
adb logcat -c
adb logcat | findstr /i "MonoDroid FATAL XamlParse"
```

## Troubleshooting

| Symptom | Cause and fix |
|---|---|
| Crash: `No view found for id ... jumpCut` | Stale install or resources after fast deployment. `adb uninstall com.aero.scanner.mobile`, delete `obj` and `bin`, deploy again. |
| Crash: `StaticResource not found for key X` | `Styles.xaml` is the MAUI template and uses its colour keys. Every key it references must exist in `Resources/Styles/Colors.xaml`. |
| Red "Configuration Error" screen | `HhtName`, `Tenant` or `GatewayUrl` is empty in `appsettings.json`. |
| "Cannot reach the server" | Aspire is not running, wrong port, or `GatewayUrl` is not `10.0.2.2` in the emulator. |
| Login says tenant not found | `Tenant` does not match a tenant id (`AYT`, `SAW`) in the tenant catalog, or the tenant is inactive. |
| Login says wrong username or password | Accounts exist only if `Seed:AdminPassword` was set when the migrations ran. |
| Content looks rotated in the emulator | The app is portrait only. Keep the emulator in portrait. |
| Build fails on `.exe` copy | A running instance locks the file. Stop it, then build again. |

## Build rules

- Warnings are errors; code style is enforced in the build (`Directory.Build.props`). Private fields and
  constants are `_camelCase`, unused usings fail the build.
- `dotnet build Aero.slnx` must finish with 0 errors and 0 warnings.
- The project is not built by CI (it needs the Android workload).

## Open issues

- `ExitPassword` is plain text in the embedded `appsettings.json` (tracked in `docs/review/scanner-tmp-status.md`, item 24).
  It should come from per-device or per-tenant configuration.
- `GatewayUrl`, `Tenant` and `HhtName` are baked into the build. A real rollout needs a way to set them per device.
- No tests cover the mobile project (Android-only target); `AuthService` refresh and 401 replay logic is untested.
- Not covered by `tests/Aero.Architecture.Tests`.

## Next steps

1. Departure and arrival flight lists with real data.
2. `/api/scans` endpoints in the Scanner API, then the load, force load and unload screens.
3. Barcode scanner integration for the target HHT model.
4. Decide on offline behaviour (local queue and sync).
5. Remaining menu screens (queries, vehicles, status).
