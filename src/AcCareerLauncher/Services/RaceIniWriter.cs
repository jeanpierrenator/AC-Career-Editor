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

        sb.AppendLine("[HEADER]");
        sb.AppendLine("VERSION=2");
        sb.AppendLine("__CM_FEATURE_SET=2");
        sb.AppendLine();

        sb.AppendLine("[RACE]");
        sb.AppendLine($"MODEL={config.CarId.ToLowerInvariant()}");
        sb.AppendLine("MODEL_CONFIG=");
        sb.AppendLine($"SKIN={config.SkinId.ToLowerInvariant()}");
        sb.AppendLine($"TRACK={config.TrackId.ToLowerInvariant()}");
        sb.AppendLine($"CONFIG_TRACK={config.TrackConfigId.ToLowerInvariant()}");
        sb.AppendLine("CARS=1");
        sb.AppendLine("AI_LEVEL=90");
        sb.AppendLine("DRIFT_MODE=false");
        sb.AppendLine($"RACE_LAPS={config.Laps.ToString(CultureInfo.InvariantCulture)}");
        sb.AppendLine("FIXED_SETUP=false");
        sb.AppendLine("PENALTIES=true");
        sb.AppendLine("JUMP_START_PENALTY=0");
        sb.AppendLine();

        sb.AppendLine("[CAR_0]");
        sb.AppendLine("SETUP=");
        sb.AppendLine($"SKIN={config.SkinId.ToLowerInvariant()}");
        sb.AppendLine("MODEL=-");
        sb.AppendLine("MODEL_CONFIG=");
        sb.AppendLine("BALLAST=0");
        sb.AppendLine("RESTRICTOR=0");
        sb.AppendLine("DRIVER_NAME=Player");
        sb.AppendLine("NATION_CODE=GBR");
        sb.AppendLine("NATIONALITY=gb");
        sb.AppendLine();

        sb.AppendLine("[SESSION_0]");
        sb.AppendLine("NAME=Test Race");
        sb.AppendLine("TYPE=3"); // 3 = Race (see actools SessionType enum)
        sb.AppendLine($"LAPS={config.Laps.ToString(CultureInfo.InvariantCulture)}");
        sb.AppendLine("DURATION_MINUTES=0");
        sb.AppendLine("SPAWN_SET=START");
        sb.AppendLine("STARTING_POSITION=0");
        sb.AppendLine();

        sb.AppendLine("[GROOVE]");
        sb.AppendLine("VIRTUAL_LAPS=10");
        sb.AppendLine("MAX_LAPS=30");
        sb.AppendLine("STARTING_LAPS=0");
        sb.AppendLine();

        sb.AppendLine("[OPTIONS]");
        sb.AppendLine("USE_MPH=false");
        sb.AppendLine();

        return sb.ToString();
    }
}