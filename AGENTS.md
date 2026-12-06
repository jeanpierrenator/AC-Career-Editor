# AGENTS.md

## Project overview

**Assetto Corsa Custom Career Mode** — a minimal .NET 8 WPF desktop app that launches a single test race in Assetto Corsa via Content Manager / CSP. It writes a `race.ini` session file and starts the game executable directly, bypassing the CM menu.

Out of scope for now: money system, full garage, reward calculation.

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
├── Models/TestRaceConfig.cs    # car, skin, track, layout, laps (immutable record-style)
└── Services/
    ├── AcPathService.cs        # AC root validation + car/track/config/skin enumeration
    ├── RaceIniWriter.cs        # builds and writes race.ini
    ├── GameLauncher.cs         # resolves and starts acs.exe / AssettoCorsa.exe
    ├── AppSettings.cs          # persists AC path to %AppData%/AcCareerLauncher/settings.json
    └── LogService.cs           # event-based log sink consumed by MainWindow
```

`MainWindow.xaml.cs` is the only UI code-behind; it wires services to controls. Keep new features behind service classes, not in the code-behind.

## Domain knowledge (Assetto Corsa / Content Manager)

- **race.ini location**: `Documents/Assetto Corsa/cfg/race.ini` (NOT the AC install folder). Written fresh on every launch.
- **Launch mechanism**: write race.ini → start `acs.exe` (SSE starter) with working directory = AC root. CSP reads race.ini and joins that session. Fallback: official `AssettoCorsa.exe`.
- **AC root validation** (mirrors Content Manager): folder must contain `content/cars`, `apps`, and `acs.exe` or `acs_pro.exe`.
- **race.ini format** (matches actools, `gro-ove/actools` on GitHub — the authoritative reference):
  - `[HEADER] VERSION=2`, `__CM_FEATURE_SET=2`
  - `[RACE]` MODEL, SKIN, TRACK, CONFIG_TRACK, CARS, AI_LEVEL, RACE_LAPS, FIXED_SETUP, PENALTIES, JUMP_START_PENALTY
  - `[CAR_0]` SETUP, SKIN, MODEL=-, DRIVER_NAME, NATION_CODE, NATIONALITY
  - `[SESSION_0]` NAME, TYPE (3 = Race), LAPS, DURATION_MINUTES, SPAWN_SET (`START`/`PIT`/`HOTLAP_START`), STARTING_POSITION
  - `[GROOVE]`, `[OPTIONS] USE_MPH`
- Car ids come from `content/cars/*` folders containing `ui_car.json`; track layouts are subfolders of the track folder; default skin is the first `skins/` subfolder or `id_default`.

## Conventions

- C# with nullable reference types enabled, implicit usings on. Note: WPF projects do NOT get `System.IO` implicitly — add it explicitly.
- No third-party NuGet dependencies without strong justification; BCL only (System.Text.Json for settings).
- Comments only where they explain non-obvious domain behavior (e.g., race.ini key meanings), not obvious code.
- UI strings currently English; log messages prefixed `[INFO]` / `[ERR ]` with timestamps.