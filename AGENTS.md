# AGENTS.md

## Project overview

**Assetto Corsa Custom Career Mode** — a .NET 8 WPF desktop app that launches Assetto Corsa races directly via `acs.exe` (bypassing the Content Manager menu) and parses post-race standings from `race_out.json`.

Out of scope for now: multi-race championship series/calendars, car tuning/upgrades, and mixed-class AI opponent grids.

## Build & run

```powershell
dotnet build                                # from repo root (AcCareerLauncher.slnx)
dotnet run --project src/AcCareerLauncher  # launches the WPF app
```

No lint/test tooling is configured yet. Target framework is `net8.0-windows`; both .NET 8 and 11 SDKs are installed — keep targeting net8.0.
after every modification build the project and check error

## Architecture

UI is kept separate from business logic; all game interaction lives in `Services/`:

```
src/AcCareerLauncher/
├── Models/
│   ├── TestRaceConfig.cs       # player car/skin, track/layout, weather, laps, start pos, AI grid
│   ├── RaceResult.cs           # parsed post-race standings (RaceResult / DriverResult)
│   ├── CarInfo.cs              # installed car metadata (name, brand, class, specs, dealership price)
│   └── CareerProfile.cs        # career profile, owned cars, race history & reward breakdown
└── Services/
    ├── AcPathService.cs        # AC root validation + car/track/layout/skin/weather enumeration
    ├── CarCatalogService.cs    # parses ui_car.json metadata and estimates dealership prices
    ├── CareerService.cs        # persists career state to %AppData%/AcCareerLauncher/career.json
    ├── RewardCalculator.cs     # computes credit payouts from laps, grid, AI level & position
    ├── RaceIniWriter.cs        # builds and writes race.ini (including [CAR_1..N] AI grid)
    ├── GameLauncher.cs         # resolves and starts acs.exe / AssettoCorsa.exe
    ├── RaceResultReader.cs     # snapshots & parses Documents/Assetto Corsa/out/race_out.json
    ├── AppSettings.cs          # persists AC path to %AppData%/AcCareerLauncher/settings.json
    └── LogService.cs           # event-based log sink consumed by MainWindow
```

`MainWindow.xaml.cs` is the only UI code-behind; it wires services to controls. Keep new features behind service classes, not in the code-behind.

## Career Core & Editor (new projects)

- **`src/AcCareerCore/`** (`net8.0`, no dependencies) — shared models and services: `CareerPackageService` (creates/loads/saves/validates a career pack folder), `AcCatalogService` (parses installed `ui_car.json`/`ui_track.json`, estimates prices, resolves preview images), plus `RaceEligibilityService`, `RewardCalculator`, `TimeOfDayHelper`. A career pack is a plain folder: `career.json` (manifest), `cars.json` (car list with price/availability), `championships/*.json` (one file per championship), `save.json` (player progress). All JSON is camelCase, indented, comment- and trailing-comma-tolerant — designed to be hand-editable by humans or AI agents.
- **`src/AcCareerEditor/`** (`net8.0-windows`, WPF, references AcCareerCore) — GUI editor for career packs: car gallery with filters, price/availability editing, championship & race editors (track, weather, time of day, laps, AI, payouts), validation. Run with `dotnet run --project src/AcCareerEditor`.
- **`src/AcCareerLauncher/` remains the standalone single-race prototype** with its own duplicated services; it does not reference AcCareerCore yet. Launcher integration (consuming career packs, championship race engine) is future work.

## Domain knowledge (Assetto Corsa / Content Manager)

- **race.ini location**: `Documents/Assetto Corsa/cfg/race.ini` (NOT the AC install folder). Written fresh on every launch.
- **race_out.json location**: `Documents/Assetto Corsa/out/race_out.json`. AC only writes this file when a session exits and overwrites it on the next session; `RaceResultReader` snapshots its timestamp/size before launch and parses it only if updated after `acs.exe` exits.
- **Launch mechanism**: write race.ini → snapshot `race_out.json` → start `acs.exe` (SSE starter) with working directory = AC root. CSP hooks `acs.exe` directly via DLLs in the AC root without needing Content Manager open. Fallback: official `AssettoCorsa.exe`.
- **AC root validation** (mirrors Content Manager): folder must contain `content/cars`, `apps`, and `acs.exe` or `acs_pro.exe`.
- **race.ini format** (matches actools / Kunos INI conventions):
  - `[HEADER] VERSION=2`, `__CM_FEATURE_SET=2`
  - `[RACE]` MODEL, SKIN, TRACK, CONFIG_TRACK (empty for single-layout tracks), CARS (`1 + AiCount`), AI_LEVEL, DRIFT_MODE, RACE_LAPS, FIXED_SETUP, PENALTIES, JUMP_START_PENALTY
  - `[CAR_0]` SETUP, SKIN, MODEL=-, BALLAST, RESTRICTOR, DRIVER_NAME, NATION_CODE, NATIONALITY; `[CAR_1..N]` for AI opponents (`MODEL`, `SKIN`, `AI_LEVEL`, `AI_AGGRESSION`, `DRIVER_NAME`)
  - `[SESSION_0]` NAME, TYPE (3 = Race), LAPS, DURATION_MINUTES, SPAWN_SET (`START`/`PIT`/`HOTLAP_START`), STARTING_POSITION (`1` = P1 through `1 + AiCount`)
  - `[WEATHER]` (`NAME` from `content/weather`, preferring `3_clear`), `[LIGHTING]`, `[TEMPERATURE]`, `[WIND]`, `[DYNAMIC_TRACK]`, `[LAP_INVALIDATOR]`, `[GROOVE]`, `[OPTIONS] USE_MPH`, `[REPLAY]`, `[REMOTE]`, `[RESTART]`, `[BENCHMARK]`, `[AUTOSPAWN]`
- Car ids come from `content/cars/*` folders containing `ui/ui_car.json` (or `data/*.ini`); multi-layout track ids come from `content/tracks/<id>/ui/<layout>/ui_track.json` (with fallbacks to `models_<layout>.ini` or non-asset subfolders containing `data/`), whereas single-layout tracks return no layouts (`CONFIG_TRACK=`). Skin ids come from `skins/*` subfolders (or empty string if none exist).

## Conventions

- C# with nullable reference types enabled, implicit usings on. Note: WPF projects do NOT get `System.IO` implicitly — add it explicitly.
- No third-party NuGet dependencies without strong justification; BCL only (System.Text.Json for settings).
- Comments only where they explain non-obvious domain behavior (e.g., race.ini key meanings), not obvious code.
- UI strings currently English; log messages prefixed `[INFO]` / `[ERR ]` with timestamps.