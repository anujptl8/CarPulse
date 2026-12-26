# Car Pulse

Offline-first Android app for tracking fuel, maintenance, upgrades, and running costs. Built with .NET 10 MAUI for Android 16 (API 36, `arm64-v8a`).

Developed by Blue.

## Download

Grab the latest signed APK from [Releases](https://github.com/anujptl8/CarPulse/releases/latest). The app checks GitHub for updates when opened or resumed and can download and install them directly.

## What's inside

- Fuel logs with refill mileage, partial-fill estimates, bi-fuel tank support, and driving condition tags
- Service, parts, upgrades/mods, and general expense tracking with warranties and receipt photos
- Multiple vehicles with quick switching from Home and Indian car brand, model, fuel, and variant dropdowns (current and older models)
- Maintenance reminders driven by odometer and date (whichever comes first), driving-pace estimates, progress bars, snooze, and local daily alerts
- Planner (To Do, In Progress, Done) and pre-trip / seasonal checklists
- Statistics and charts with numbers directly on graphs (trends, monthly spend, cost split, mileage spread, condition comparison, station prices)
- Document vault, glovebox specs sheet (with online lookup and manual links), and tyre pressure/tread tracker (PSI / BAR)
- Trip cost, range, and efficiency calculator
- Home-screen widget, Quick Settings tile, app shortcuts, and optional fingerprint/PIN lock
- Rotating local JSON backups, CSV import/export, and printable HTML/PDF reports

Car specs data includes [VariantWise](https://variantwise.com/data) (CC BY 4.0) and historical Indian car records. Always double-check fluid and tyre specs against your owner's manual.

## Local Build & Test

Requires .NET 10 SDK, `maui-android` workload, JDK 21, and Android SDK API 36 (`build-tools;36.0.0`).

```bash
dotnet test tests/CarPulse.Core.Tests/CarPulse.Core.Tests.csproj -c Release
dotnet build src/CarPulse.App/CarPulse.App.csproj -c Release -f net10.0-android -r android-arm64
```
