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


## Local Build & Test

Prerequisites: .NET 10 SDK, `maui-android` workload, JDK 21, and Android SDK API 36 (`build-tools;36.0.0`).

```bash
dotnet test tests/CarPulse.Core.Tests/CarPulse.Core.Tests.csproj -c Release
dotnet build src/CarPulse.App/CarPulse.App.csproj -c Release -f net10.0-android -r android-arm64
```
