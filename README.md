# Assetto Corsa Custom Career Mode

A .NET 8 WPF desktop launcher for a custom Assetto Corsa career mode. It launches Assetto Corsa directly via `acs.exe` (bypassing the Content Manager menu) and reads post-race standings from `race_out.json`.

## Features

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
│   ├── TestRaceConfig.cs       # Player car/skin, track/layout, weather, laps, AI grid settings
│   └── RaceResult.cs           # Post-race standings & driver lap stats
├── Services/
│   ├── AcPathService.cs        # AC root validation + car/track/layout/skin/weather discovery
│   ├── RaceIniWriter.cs        # Generates Documents/Assetto Corsa/cfg/race.ini
│   ├── GameLauncher.cs         # Resolves and launches acs.exe / AssettoCorsa.exe
│   ├── RaceResultReader.cs     # Snapshots & parses Documents/Assetto Corsa/out/race_out.json
│   ├── AppSettings.cs          # Saves AC install path in %AppData%/AcCareerLauncher/settings.json
│   └── LogService.cs           # Timestamped log events for the UI
├── MainWindow.xaml
└── MainWindow.xaml.cs          # Thin UI code-behind wiring controls to services
```

## Planned Next Steps

1. Parse `ui/ui_car.json`, `ui/badge.png`, and `skins/<skin>/preview.jpg` to display car specs, logos, and thumbnails in the UI.
2. Add skin selection and mixed-class AI opponent grids.
3. Add persistent career save state (player bankroll, garage, car dealership, event rewards, and championship progression).
