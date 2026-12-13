# Assetto Corsa Custom Career Mode

A .NET 8 WPF desktop launcher for a custom Assetto Corsa career mode. It launches Assetto Corsa directly via `acs.exe` (bypassing the Content Manager menu) and reads post-race standings from `race_out.json`.

## Features

- **Career Profile & Persistence** — Tracks your driver name, credit balance (`30,000 Cr` starting budget, automatically adjusted if all installed cars cost more), owned garage, career stats (races, wins, podiums, total earnings), and race history in `%AppData%\AcCareerLauncher\career.json`.
- **Car Dealership & Garage** — Reads `content\cars\*\ui\ui_car.json` metadata (`name`, `brand`, `class`, `bhp`, `weight`) to price all installed cars for purchase, with search filtering, preferred skin selection, per-car race/win tracking, and `60%` resale value.
- **Career Race & Rewards** — Launches races with owned cars, selectable weather presets, skins, and starting grid slot (`P1`, `Mid-Grid`, or `Back of Grid`), then awards credits based on laps completed, AI count, AI level, finishing position, and a `+15%` fastest-lap bonus.
- **Unranked Test Race** — Preserves a separate **Test Race** tab to launch any installed car without affecting career credits, garage, or race history.
- **Direct game launch** — Detects installed cars, tracks, layouts, skins, and weather presets from your Assetto Corsa folder, writes `Documents\Assetto Corsa\cfg\race.ini`, and starts `acs.exe` (or `AssettoCorsa.exe` as fallback).
- **Configurable AI grid** — Supports `0–19` AI opponents (`[CAR_1..N]`) at `50–100%` AI level using installed skins of the selected car.
- **Post-race results parsing** — Snapshots `Documents\Assetto Corsa\out\race_out.json` before launch and parses final standings, laps completed, best lap, and total time when `acs.exe` exits.

## Requirements

- Windows with **.NET 8 Desktop Runtime / SDK** (`net8.0-windows`)
- **Assetto Corsa** installed (works with vanilla `acs.exe` and with Custom Shaders Patch hooked in the AC root; Content Manager does not need to be running)

## Build & Run

```powershell
dotnet build
dotnet run --project src/AcCareerLauncher
```

## Architecture

```text
src/AcCareerLauncher/
├── Models/
│   ├── TestRaceConfig.cs       # Player car/skin, track/layout, weather, laps, start pos, AI grid settings
│   ├── RaceResult.cs           # Post-race standings & driver lap stats
│   ├── CarInfo.cs              # Installed car metadata (name, brand, class, specs, dealership price)
│   └── CareerProfile.cs        # Career profile, owned cars, race history records & reward breakdown
├── Services/
│   ├── AcPathService.cs        # AC root validation + car/track/layout/skin/weather discovery
│   ├── CarCatalogService.cs    # Parses ui_car.json metadata and computes dealership prices
│   ├── CareerService.cs        # Persists career state in %AppData%/AcCareerLauncher/career.json
│   ├── RewardCalculator.cs     # Computes race credit payouts and fastest-lap bonuses
│   ├── RaceIniWriter.cs        # Generates Documents/Assetto Corsa/cfg/race.ini
│   ├── GameLauncher.cs         # Resolves and launches acs.exe / AssettoCorsa.exe
│   ├── RaceResultReader.cs     # Snapshots & parses Documents/Assetto Corsa/out/race_out.json
│   ├── AppSettings.cs          # Saves AC install path in %AppData%/AcCareerLauncher/settings.json
│   └── LogService.cs           # Timestamped log events for the UI
├── MainWindow.xaml
└── MainWindow.xaml.cs          # Thin UI code-behind wiring controls to services
```

## Planned Next Steps

1. Parse `ui/badge.png` and `skins/<skin>/preview.jpg` to display car logos and skin thumbnails in the UI.
2. Add mixed-class AI opponent grids.
3. Add multi-race championship series and event calendar progression.
