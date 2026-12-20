using System.Globalization;
using System.IO;
using System.Text;
using AcCareerLauncher.Models;

namespace AcCareerLauncher.Services;

/// <summary>
/// Writes the race.ini that Content Manager / CSP reads when Assetto Corsa starts.
/// The file lives in Documents/Assetto Corsa/cfg/race.ini and follows the same format
/// used by actools (HEADER VERSION=2, RACE, CAR_0, SESSION_0 sections).
/// </summary>
public class RaceIniWriter
{
    /// <summary>
    /// Path of the race.ini in the current user's Assetto Corsa documents folder.
    /// </summary>
    public string GetRaceIniPath()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(documents, "Assetto Corsa", "cfg", "race.ini");
    }

    public void Write(TestRaceConfig config)
    {
        var path = GetRaceIniPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        File.WriteAllText(path, BuildIniContent(config), new UTF8Encoding(false));
    }

    private static string BuildIniContent(TestRaceConfig config)
    {
        var sb = new StringBuilder();

        var laps = config.Laps.ToString(CultureInfo.InvariantCulture);
        var aiCount = Math.Clamp(config.AiCount, 0, 19);
        var totalCars = 1 + aiCount;
        var aiLevel = Math.Clamp(config.AiLevel, 50, 100);
        var aiAggression = Math.Clamp(config.AiAggression, 0, 100);
        var startingPosition = Math.Clamp(config.StartingPosition, 1, totalCars);
        var driverName = string.IsNullOrWhiteSpace(config.DriverName) ? "Player" : config.DriverName.Trim();
        var sessionName = string.IsNullOrWhiteSpace(config.SessionName) ? "Test Race" : config.SessionName.Trim();

        sb.AppendLine("[HEADER]");
        sb.AppendLine("VERSION=2");
        sb.AppendLine("__CM_FEATURE_SET=2");
        sb.AppendLine();

        sb.AppendLine("[RACE]");
        sb.AppendLine($"MODEL={config.CarId}");
        sb.AppendLine("MODEL_CONFIG=");
        sb.AppendLine($"SKIN={config.SkinId}");
        sb.AppendLine($"TRACK={config.TrackId}");
        sb.AppendLine($"CONFIG_TRACK={config.TrackConfigId}");
        sb.AppendLine($"CARS={totalCars.ToString(CultureInfo.InvariantCulture)}");
        sb.AppendLine($"AI_LEVEL={aiLevel.ToString(CultureInfo.InvariantCulture)}");
        sb.AppendLine("DRIFT_MODE=0");
        sb.AppendLine($"RACE_LAPS={laps}");
        sb.AppendLine("FIXED_SETUP=0");
        sb.AppendLine("PENALTIES=1");
        sb.AppendLine("JUMP_START_PENALTY=0");
        sb.AppendLine();

        sb.AppendLine("[CAR_0]");
        sb.AppendLine("SETUP=");
        sb.AppendLine($"SKIN={config.SkinId}");
        sb.AppendLine("MODEL=-");
        sb.AppendLine("MODEL_CONFIG=");
        sb.AppendLine("BALLAST=0");
        sb.AppendLine("RESTRICTOR=0");
        sb.AppendLine($"DRIVER_NAME={driverName}");
        sb.AppendLine("NATION_CODE=GBR");
        sb.AppendLine("NATIONALITY=gb");
        sb.AppendLine();

        for (var i = 1; i <= aiCount; i++)
        {
            var slot = i - 1 < config.AiOpponents.Count ? config.AiOpponents[i - 1] : null;
            var aiModel = slot is not null && !string.IsNullOrWhiteSpace(slot.CarId) ? slot.CarId : config.CarId;
            var aiSkin = slot is not null ? slot.SkinId : ResolveAiSkin(config, i);
            var aiDriverName = slot is not null && !string.IsNullOrWhiteSpace(slot.DriverName)
                ? slot.DriverName
                : $"AI Driver {i.ToString(CultureInfo.InvariantCulture)}";

            sb.AppendLine($"[CAR_{i.ToString(CultureInfo.InvariantCulture)}]");
            sb.AppendLine("SETUP=");
            sb.AppendLine($"SKIN={aiSkin}");
            sb.AppendLine($"MODEL={aiModel}");
            sb.AppendLine("MODEL_CONFIG=");
            sb.AppendLine($"AI_LEVEL={aiLevel.ToString(CultureInfo.InvariantCulture)}");
            sb.AppendLine($"AI_AGGRESSION={aiAggression.ToString(CultureInfo.InvariantCulture)}");
            sb.AppendLine("BALLAST=0");
            sb.AppendLine("RESTRICTOR=0");
            sb.AppendLine($"DRIVER_NAME={aiDriverName}");
            sb.AppendLine("NATION_CODE=ITA");
            sb.AppendLine("NATIONALITY=it");
            sb.AppendLine();
        }

        sb.AppendLine("[SESSION_0]");
        sb.AppendLine($"NAME={sessionName}");
        sb.AppendLine("TYPE=3"); // 3 = Race (see actools SessionType enum)
        sb.AppendLine($"LAPS={laps}");
        sb.AppendLine("DURATION_MINUTES=0");
        sb.AppendLine("SPAWN_SET=START");
        sb.AppendLine($"STARTING_POSITION={startingPosition.ToString(CultureInfo.InvariantCulture)}");
        sb.AppendLine();

        sb.AppendLine("[WEATHER]");
        sb.AppendLine($"NAME={config.WeatherId}");
        sb.AppendLine();

        sb.AppendLine("[LIGHTING]");
        sb.AppendLine($"SUN_ANGLE={Math.Clamp(config.SunAngle, -80, 80).ToString(CultureInfo.InvariantCulture)}");
        sb.AppendLine($"TIME_MULT={Math.Max(0.1, config.TimeMultiplier).ToString("0.##", CultureInfo.InvariantCulture)}");
        sb.AppendLine("CLOUD_SPEED=0.2");
        sb.AppendLine();

        sb.AppendLine("[TEMPERATURE]");
        sb.AppendLine($"AMBIENT={config.AmbientTempC.ToString(CultureInfo.InvariantCulture)}");
        sb.AppendLine($"ROAD={config.RoadTempC.ToString(CultureInfo.InvariantCulture)}");
        sb.AppendLine();

        sb.AppendLine("[WIND]");
        sb.AppendLine($"SPEED_KMH_MIN={Math.Max(0, config.WindSpeedMinKmh).ToString(CultureInfo.InvariantCulture)}");
        sb.AppendLine($"SPEED_KMH_MAX={Math.Max(config.WindSpeedMinKmh, config.WindSpeedMaxKmh).ToString(CultureInfo.InvariantCulture)}");
        sb.AppendLine($"DIRECTION_DEG={((config.WindDirectionDeg % 360 + 360) % 360).ToString(CultureInfo.InvariantCulture)}");
        sb.AppendLine();

        sb.AppendLine("[DYNAMIC_TRACK]");
        sb.AppendLine($"SESSION_START={Math.Clamp(config.TrackGripPercent, 0, 100).ToString(CultureInfo.InvariantCulture)}");
        sb.AppendLine("RANDOMNESS=0");
        sb.AppendLine("SESSION_TRANSFER=80");
        sb.AppendLine("LAP_GAIN=30");
        sb.AppendLine();

        sb.AppendLine("[LAP_INVALIDATOR]");
        sb.AppendLine("ALLOWED_TYRES_OUT=-1");
        sb.AppendLine();

        sb.AppendLine("[GROOVE]");
        sb.AppendLine("VIRTUAL_LAPS=10");
        sb.AppendLine("MAX_LAPS=30");
        sb.AppendLine("STARTING_LAPS=0");
        sb.AppendLine();

        sb.AppendLine("[OPTIONS]");
        sb.AppendLine("USE_MPH=0");
        sb.AppendLine();

        sb.AppendLine("[REPLAY]");
        sb.AppendLine("ACTIVE=0");
        sb.AppendLine();

        sb.AppendLine("[REMOTE]");
        sb.AppendLine("ACTIVE=0");
        sb.AppendLine();

        sb.AppendLine("[RESTART]");
        sb.AppendLine("ACTIVE=0");
        sb.AppendLine();

        sb.AppendLine("[BENCHMARK]");
        sb.AppendLine("ACTIVE=0");
        sb.AppendLine();

        sb.AppendLine("[AUTOSPAWN]");
        sb.AppendLine("ACTIVE=1");
        sb.AppendLine();

        return sb.ToString();
    }

    private static string ResolveAiSkin(TestRaceConfig config, int index)
    {
        if (config.AvailableSkins.Count == 0)
        {
            return config.SkinId;
        }

        return config.AvailableSkins[index % config.AvailableSkins.Count];
    }
}