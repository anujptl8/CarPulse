# Car Pulse

Offline-first personal vehicle fuel, maintenance, and expense tracker built with .NET 10 MAUI for Android 16 (API 36, `arm64-v8a`).

Developed by Blue.

## Features

- Fuel refill logging with partial-fill averaging, full-tank efficiency chains, bi-fuel tank support, and driving condition tags
- Service, parts replacement, warranty, and recurring expense logs
- Timeline feed, trip log with timer, station price history, and offline trip/range calculator
- Charts and statistics with 1M / 3M / 6M / 1Y / All Time filters
- Maintenance reminders with local daily notifications, boot rescheduling, and starter schedule templates
- Offline document vault, vehicle glovebox specs, and tyre pressure/tread tracker (PSI / BAR)
- Home-screen widget, Quick Settings tile, app shortcuts, and optional biometric app lock
- Local rotating JSON backups, CSV import/export, and printable HTML/PDF reports
- Optional on-demand VIN decoding (NHTSA vPIC) when internet access is enabled

## Project Layout

- `src/CarPulse.Core` — Domain models, efficiency calculator, analytics, CSV/JSON/HTML services (`net10.0`)
- `src/CarPulse.App` — Android UI, SQLite storage, and platform integrations (`net10.0-android`, `android-arm64`)
- `tests/CarPulse.Core.Tests` — xUnit tests for core logic (`net10.0`)

## Local Build & Test

Prerequisites: .NET 10 SDK, `maui-android` workload, JDK 21, and Android SDK API 36 (`build-tools;36.0.0`).

```bash
dotnet test tests/CarPulse.Core.Tests/CarPulse.Core.Tests.csproj -c Release
dotnet build src/CarPulse.App/CarPulse.App.csproj -c Release -f net10.0-android -r android-arm64
```

## CI / CD

The GitHub Actions workflow in `.github/workflows/android-ci.yml`:

1. Runs `CarPulse.Core.Tests` on every push and pull request to `main`.
2. Builds the Release `arm64-v8a` APK and uploads it along with its `.sha256` checksum as a workflow artifact.
3. Updates the rolling `latest` GitHub Release assets (`CarPulse-arm64.apk` and `.sha256`) on every push to `main` (and on manual workflow runs).
4. Publishes a versioned GitHub Release automatically when a `v*` tag is pushed.

### Optional Release Signing

If these repository secrets are configured, CI signs the APK with your release keystore (otherwise it falls back to the default debug keystore):

- `ANDROID_KEYSTORE_BASE64`
- `ANDROID_KEYSTORE_PASSWORD`
- `ANDROID_KEY_ALIAS`
- `ANDROID_KEY_PASSWORD`
