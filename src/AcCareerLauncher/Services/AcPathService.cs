using System.IO;

namespace AcCareerLauncher.Services;

/// <summary>
/// Validates the Assetto Corsa install folder and enumerates installed cars, tracks and layouts.
/// The validation rules mirror Content Manager's own AC root check:
/// content/cars + apps folders must exist and acs.exe (or acs_pro.exe) must be present.
/// </summary>
public class AcPathService
{
    public bool IsAcRoot(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return false;
        }

        return Directory.Exists(Path.Combine(directory, "content", "cars"))
               && Directory.Exists(Path.Combine(directory, "apps"))
               && (File.Exists(Path.Combine(directory, "acs.exe")) || File.Exists(Path.Combine(directory, "acs_pro.exe")));
    }

    public IReadOnlyList<string> ListCars(string acRoot)
    {
        return ListContentFolders(acRoot, "cars", hasUiCarJson: true);
    }

    public IReadOnlyList<string> ListTracks(string acRoot)
    {
        return ListContentFolders(acRoot, "tracks", hasUiCarJson: false);
    }

    /// <summary>
    /// Track layouts are the subfolders of the track folder (e.g. ks_midio/gp, ks_midio/eu).
    /// </summary>
    public IReadOnlyList<string> ListTrackConfigs(string acRoot, string trackId)
    {
        var trackDir = Path.Combine(acRoot, "content", "tracks", trackId);
        if (!Directory.Exists(trackDir))
        {
            return Array.Empty<string>();
        }

        return Directory.GetDirectories(trackDir)
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrEmpty(name))
            .Cast<string>()
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Skins are the subfolders of the car folder. Returns "id_default" when no skin folders exist,
    /// which is the skin id Assetto Corsa falls back to for the default livery.
    /// </summary>
    public string GetDefaultSkinId(string acRoot, string carId)
    {
        var skinsDir = Path.Combine(acRoot, "content", "cars", carId, "skins");
        if (!Directory.Exists(skinsDir))
        {
            return "id_default";
        }

        var first = Directory.GetDirectories(skinsDir).FirstOrDefault();
        return first is null ? "id_default" : Path.GetFileName(first);
    }

    private static IReadOnlyList<string> ListContentFolders(string acRoot, string category, bool hasUiCarJson)
    {
        var dir = Path.Combine(acRoot, "content", category);
        if (!Directory.Exists(dir))
        {
            return Array.Empty<string>();
        }

        return Directory.GetDirectories(dir)
            .Where(sub => !hasUiCarJson || IsCarFolder(sub))
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrEmpty(name))
            .Cast<string>()
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// A car folder is recognized by ui/ui_car.json (Content Manager / CSP layout),
    /// falling back to a data/ folder with at least one .ini — some older mods lack the ui json.
    /// </summary>
    private static bool IsCarFolder(string carDir)
    {
        if (File.Exists(Path.Combine(carDir, "ui", "ui_car.json")))
        {
            return true;
        }

        var dataDir = Path.Combine(carDir, "data");
        return Directory.Exists(dataDir) && Directory.EnumerateFiles(dataDir, "*.ini").Any();
    }
}