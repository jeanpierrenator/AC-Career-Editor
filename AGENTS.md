# AGENTS.md

**Assetto Corsa Custom Career Mode** — .NET 8 solution (`AcCareerLauncher.slnx`) with a shared core library, career pack editor, and direct `acs.exe` race launcher.

## Build & Run

```powershell
dotnet build AcCareerLauncher.slnx --no-restore
dotnet run --project src/AcCareerLauncher
dotnet run --project src/AcCareerEditor
```

- Target `net8.0` / `net8.0-windows` (do not upgrade to .NET 11).
- No lint/test suite configured; **build after every edit and verify 0 errors**.

## Architecture

- **`src/AcCareerCore/`** (`net8.0`, BCL only): shared models (`CareerDefinition`, `CareerSave`, `CarInfo`, `TrackInfo`) and services (`CareerPackageService`, `AcCatalogService`, `AcPathService`, `AppSettings`, `RaceEligibilityService`, `RewardCalculator`, `TimeOfDayHelper`).
  - Career pack folder layout: `career.json` (manifest), `cars.json` (prices & `CarAvailability`: `NewOnly`/`AftermarketOnly`/`NewAndAftermarket`/`PrizeOnly`), `championships/*.json`, `save.json` (player progress). All JSON is camelCase, indented, comment/trailing-comma tolerant.
- **`src/AcCareerEditor/`** (`net8.0-windows`, WPF, refs `AcCareerCore`): GUI editor for career packs (car catalog, prices/availability, championships, races, entry conditions, prize cars, validation).
- **`src/AcCareerLauncher/`** (`net8.0-windows`, WPF, refs `AcCareerCore`): plays career packs (championships, eligibility, new/aftermarket dealership, garage, race history) or standalone/test races.
  - `Services/`: `CareerService` (pack `save.json` or `%AppData%/AcCareerLauncher/career.json`), `RaceIniWriter`, `GameLauncher`, `RaceResultReader`, `LogService`.
  - `Models/`: `TestRaceConfig`, `RaceResult`.
  - Keep business logic in `Services/`, not `MainWindow.xaml.cs`.

## Assetto Corsa Domain Rules

- **AC root check**: must contain `content/cars`, `apps`, and `acs.exe` or `acs_pro.exe`.
- **Car/track/skin IDs**: cars from `content/cars/*` with `ui/ui_car.json` or `data/*.ini`; multi-layout tracks from `content/tracks/<id>/ui/<layout>/ui_track.json` (fallback `models_<layout>.ini` or `*/data`); single-layout tracks use `CONFIG_TRACK=`.
- **`race.ini`**: `Documents/Assetto Corsa/cfg/race.ini` (written fresh per launch). Launches `acs.exe` (fallback `AssettoCorsa.exe`) with `WorkingDirectory = acRoot`. Uses `[HEADER] VERSION=2`, `__CM_FEATURE_SET=2`, `[RACE]`, `[CAR_0..N]`, `[SESSION_0]` (`TYPE=3`), `[WEATHER]`, `[LIGHTING]` (`SUN_ANGLE` via `TimeOfDayHelper`), `[TEMPERATURE]`, `[WIND]`, `[DYNAMIC_TRACK]`.
- **`race_out.json`**: `Documents/Assetto Corsa/out/race_out.json` (written on session exit). `RaceResultReader` snapshots timestamp/length before launch and parses only when updated.
- **Shared settings**: `%AppData%/AcCareerLauncher/settings.json` (`AcRootPath`, `LastCareerPath`).

## Conventions

- Nullable reference types + implicit usings enabled (**WPF projects still need explicit `using System.IO;`**).
- BCL only — no third-party NuGet packages without strong justification.
- English UI strings; log messages prefixed `[INFO]` / `[ERR ]` with timestamps.
- Comments only for non-obvious domain behavior.
