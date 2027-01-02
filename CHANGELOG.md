# Changelog

## v3.9.6

- **Cleaner categorized Settings menu:** Split Settings into clear category screens—**General**, **Trip Settings**, **Reminders & Security**, **Backup & Restore**, and **Exports & Reports**—with live summaries on each row, while keeping **Update Available**, **Check for Updates**, and **What's New** right at hand.
- **Gear icon on Trips page:** Kept the quick Trip Settings shortcut on the Trips screen and changed it to a compact gear icon with no text.

## v3.9.5

- **Fixed auto app start failure on car connect:** Car Pulse now opens directly to the **Trips** tab (instead of Home) when your car Bluetooth connects, checks Location (prompting on screen if it's off), and starts recording. Added a **Display over other apps (auto-open)** item to the Trip Settings checklist so Android allows bringing the app to the front automatically.
- **Fixed auto trip end failure on bluetooth disconnect:** Trips now reliably end and save when your car Bluetooth disconnects by listening inside the live recording service itself (plus a 10-second Bluetooth connection watchdog and direct in-process handling instead of a fragile background service intent), with a quick 12-second reconnect check before saving.

## v3.9.4

- **Version history & changelogs:** Added a **What's New / Changelog** screen in Settings so you can view what changed in the current version and every previous version anytime—even offline.
- **Update changelog before updating:** The Update Available card in Settings (plus the update popup and manual check dialog) now displays what's new in the latest release with **Update Now** and **Postpone (2 days)** buttons so you can decide before installing.
- **Previous refuel price default:** Adding a refuel now fills in the fuel price from your previous refuel for that tank (still editable anytime), and leaves the field blank if there's no previous price recorded.

## v3.9.3

- **Automatic Bluetooth trip recording in the background:** Linked car Bluetooth devices can now wake Car Pulse and start recording GPS trips even when the app is closed, using Android's official background device wake feature (requires Location set to "Allow all the time", unrestricted background battery, and your phone's Location switch turned on).
- **Detects already-connected car Bluetooth:** Opening or returning to Car Pulse (or the Trips tab) now checks if your car Bluetooth is already connected—across hands-free, audio, and standard Bluetooth—and starts recording right away, while respecting manual stops until Bluetooth reconnects.
- **Background Auto-Start Checklist & activity log:** Added a live checklist in Trip Settings with one-tap buttons for allowing background activity, linking car Bluetooth wake, permissions, a manual "Check BT Now" button, and a recent activity log to see why any trip did or didn't auto-start.
- **Fixed average speed higher than top speed:** Fixed GPS zig-zag and short signal gaps inflating average speed above top speed on short drives.

## v3.9.2

- **Engine Off vs Idle time:** When short drives are clubbed together, the parked time between them (from when you turned the car off until you started it again) now shows separately as **Engine Off** instead of looking like idling.
- **Accurate average speed & idle share:** Trip Details, trip cards, and Trip Insights now use actual engine-on drive time for average speed and show **Idle % of drive** so you can better track fuel spent idling vs driving. Also trims the extra 45-second wait after Bluetooth disconnects.

## v3.9.1

- **Complete App Backup (.zip):** Back up everything in one file—vehicles, refuels, service logs, trips, GPS routes, reminders, planner, checklists, tyre logs, saved places, settings, and attached photos/documents—with built-in checksum verification so nothing is lost if you reinstall or switch phones.
- **Separate category backups:** Save and restore Garage & Specs, Refuels, Service & Mods, Trips & GPS Tracks, Reminders, Planner & Checklists, Tyre Logs, Documents Vault, and Saved Places separately, for either all vehicles or just your active vehicle.
- **New Backup & Restore Center:** Added a dedicated screen (from Settings) with live item counts, a list of backups saved on your phone (Restore, Share, Delete), merge or replace options when restoring, section picking from complete backups, and an automatic safety snapshot before every restore.

## v3.9.0

- **On-screen Location prompt:** Replaced the notification-bar GPS alert with an on-screen "Turn on Location to start a trip" dialog (Turn On / Cancel), and recording starts automatically once you switch Location on and return to the app.
- **More accurate place names & Saved Places:** Place lookups now check your Saved Places and Privacy Zones first, then your phone's built-in locator and two map sources, and keep fuller names when both ends share the same village. You can also save custom landmark names (like neighborhoods or junctions) from Trip Settings or Trip Details so they show up accurately even offline.
- **Refreshed Trip Calculator:** Added sliders, minus/plus buttons, a clearer result card with quick breakdown pills, and a "Use My Latest" button to fill in values faster.
- **More reliable trip recording:** Added a 45-second Bluetooth reconnect window so quick restarts don't split a drive, skipped tiny drives under 150 m, added automatic recovery of interrupted drives, filled in missing place names automatically when you're back online, and added a Background Battery shortcut in Trip Settings.

## v3.8.3

- **Simpler trip titles:** Trips now always use "Start → End" as their title instead of storing a separate title field, and removed the duplicate route line on trip cards.
- **Smaller, cleaner app:** Removed unused files, leftover settings, and unused database storage (including dropping the old Trip title column automatically).

## v3.8.2

- **Currency dropdown:** Replaced the free-text Currency box in Settings with a dropdown of 25 major currency symbols.
- **Club short trips together:** Added automatic trip clubbing for short back-to-back drives (defaults: up to 20 km per leg, 120 min gap between stops, 4 hr total span). Shopping/parked gaps appear on the Stops Timeline without inflating idle time, and you can split any clubbed trip or run "Club & Fix Existing Trips" in Trip Settings.
- **Fixed inaccurate top speed:** Filtered out noisy GPS jumps, coarse cell-tower points, and single-point speed spikes so Top Speed matches your real driving speed.
- **Better place names:** Switched place lookups to higher detail so towns like Wada appear properly instead of a nearby village, added editable Start/End places and a "Re-lookup Place Names" button on Trip Details, and used your Privacy Zone names (like Home/Work) privately inside the app.
- **Turn-on GPS prompt:** If Location (GPS) is off when a drive starts, Car Pulse now prompts you (or sends a notification on Bluetooth connect) with a one-tap shortcut to Location Settings.

## v3.8.1

- **Free maps without API key:** Switched Trips maps from Carto to free Esri World Street Map tiles (with automatic dark styling in dark mode), removing the API key prompt.
- **Update banner on Home:** Added a visible "Update Available" banner at the top of Home whenever a newer version is out, with Update and Postpone buttons.
- **2-day postpone & reminder toast:** Postponing an update now pauses the popup and Home banner for 2 days instead of forever (the Settings update card stays available), and shows a 5-second message letting you know you can update later in Settings.

## v3.8.0

- **New Trips tab:** Added a Trips tab in the bottom bar and moved Service & Parts into the side menu.
- **Automatic & manual drive recording:** Record drives with live speed, distance, time, GPS accuracy, and a live map—even with the app closed. Pair your vehicle's Bluetooth in My Garage → Edit to start and stop recording automatically.
- **Trip details & speed-colored maps:** View each drive on an interactive map colored by speed, with a stops timeline, hard braking/acceleration markers, fluidity score, speed bands, and linked speed and elevation charts.
- **Parked car & smart search:** Quickly see where you last parked (with a button to open it in Google Maps) and search trips by place, tag, note, date (like "yesterday" or "12 oct"), or distance (like "over 50 km").
- **Trip Insights, privacy zones & GPX:** Added Trip Insights in the side menu with an All Roads Driven map, driving calendar, and speed/idle breakdown. Add Home/Work privacy zones so exported GPX files hide those areas, and import/export GPX trips anytime.

## v3.7.5

- **Renamed Vehicles to My Garage:** Updated the side menu, page title, Home switcher, and helper prompts to say "My Garage".
- **More older variants (incl. Brezza ZDi AMT/AGS):** Added an extra Indian car specs catalog so older models like Vitara Brezza ZDi AGS (AMT) appear with cleaner automatic labels and no duplicate entries.
- **Better Vehicle Specs lookup:** Fetch Specs Online now matches vehicles even when the model name includes extra trim words (like "Brezza Zdi AMT"), and fills Tyre Size and Battery directly into their fields alongside the notes summary.

## v3.7.4

- **Fixed vehicle edit freeze:** Fixed a bug where editing a saved vehicle, changing the Make, and choosing a Model could freeze or crash the app after loading car specs once.
- **Smoother car specs loading:** Loaded car model and variant lists in the background so dropdowns stay responsive and no longer reset your chosen model or fuel filter.
- **Better error messages:** Added friendlier error messages if online car specs fail to load while editing a vehicle or checking Vehicle Specs.

## v3.7.3

- **Fuel filter & older car variants:** Added a Fuel Type dropdown before Variant selection when adding or editing a vehicle, and added older road-legal models and diesel variants (including Brezza Diesel, Ford, Chevrolet, Fiat, and Datsun).
- **Online specs & manuals:** Vehicle Specs now has a "Fetch Specs Online" button (with a reminder to verify with your official manual) plus a Vehicle Manuals section with official brand portals, archive search, and PDF search.
- **Faster update alerts:** The app now checks for a newer version immediately when opened, unlocked, or brought back to the screen instead of waiting for the next hour.
- **Updated README:** Refreshed the GitHub page to match current features and added a direct latest download link.

## v3.7

- **Switch cars from Home:** Tap the car name (or small down arrow) at the top of Home to switch between your vehicles right away or jump to Manage Vehicles.
- **Maintenance Planner:** Added a Planner screen in the side menu to track upcoming fixes, projects, and upgrades across To Do, In Progress, and Done—with priority, estimated budget, and a one-tap "Log It" button.
- **Upgrades & Mods category:** Separate "Mod" category for things like dashcams, seat covers, audio, alloys, and PPF so your routine maintenance cost stays accurate while total spend still counts them.
- **Pre-trip & seasonal checklists:** Added 5 ready-to-use checklists (Highway Trip, Monsoon Prep, Summer Check, Before Service Center, and Emergency Kit) with progress bars, completion history, and custom items.
- **Indian car dropdowns & online spec fill:** Add Vehicle now includes Indian brands and models right away, plus online fetching for variants, transmission, fuel type, tank size, and key specs (with a custom option for older or unlisted vehicles).

## v3.6.1

- **Manual update check:** Added a "Check for Updates" button in Settings showing your current version and last-checked time, so you can check for a newer version anytime.

## v3.6

- **Cleaner Home & log screens:** Removed extra shortcut buttons from Home, removed duplicate add buttons next to the "+" button, switched Filter buttons to a clear icon, and removed the 50/100/250/500 buttons from Trip Calculator.
- **Better button visibility:** Gave buttons and chips stronger contrast and clearer borders in both light and dark mode.
- **Working Efficiency Trend & faster logging:** The Efficiency Trend chart now shows refill-to-refill estimates even without full tanks. New refuels start with "Mixed" selected, and Service now includes an "Other Service" option instead of a "+ New" button.
- **Redesigned Maintenance Reminders:** Shows your driving pace, predicts whether distance or date comes first, adds progress bars, snooze, edit, pause, estimated cost, and links straight to your service history.
- **More stats & labeled charts:** Added numbers directly on charts, plus new Driving stats and Insights charts (cost donut chart, mileage spread, cost per km, weekly refuels, and station prices).

## v3.5.1

- **One clean release per update:** Stopped creating duplicate builds and extra "latest" releases. Each new version now publishes once with its own download and notes.

## v3.5

- **Cleaner menu:** Removed duplicate shortcuts and unused options (Trip Log, My Stations, VIN lookup, and the Online/Offline switch).
- **Clearer Settings:** Split Backups, CSV import/export, and Printable Reports into neat separate sections.
- **Easier refill mileage:** Each card in your Fuel Log now shows the mileage you got from that refill until the next one. The newest refill stays blank until you fill up again. (Overall averages on Home, Stats, and Charts stay the same.)
- **Hourly update checks:** Checks for new app versions at the start of every hour instead of once a day.

## v3.4

- **Car Pulse logo in side menu:** Replaced the heart icon in the menu header with the actual Car Pulse logo.
- **Better Back button:** Pressing or swiping Back from other screens takes you to Home instead of closing the app.

## v3.3

- **New app icon & splash screen:** Switched to the Electric Teal Gauge Pulse design.
- **In-app update alerts:** Notifies you inside the app when a newer version is available, with a card at the top of Settings to download and install it.
- **Versioned APK downloads:** Every release file now includes its version number in the filename.
- **Bug fixes & polish:** Fixed home-screen shortcuts, tyre pressure unit switching, distance unit settings, bi-fuel stats/exports, and multi-vehicle reminders.

## v3.2

- Initial GitHub release build.

## v3.1

- Fuel tracking, service & parts logs, reminders, document vault, vehicle specs, tyre tracker, charts, backups, and printable reports.
