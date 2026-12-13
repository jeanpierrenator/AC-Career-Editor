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

    private static readonly HashSet<string> NonLayoutTrackDirs = new(StringComparer.OrdinalIgnoreCase)
    {
        "ai", "cache", "data", "extension", "sfx", "skins", "texture", "ui"
    };

    public IReadOnlyList<string> ListTracks(string acRoot)
    {
        return ListContentFolders(acRoot, "tracks", ContentKind.Track);
    }

    public IReadOnlyList<string> ListCars(string acRoot)
    {
        return ListContentFolders(acRoot, "cars", ContentKind.Car);
    }

    /// <summary>
    /// Returns layout ids for multi-layout tracks (e.g. "gp", "sprint"), or an empty list
    /// for single-layout tracks where CONFIG_TRACK must be left blank in race.ini.
    /// </summary>
    public IReadOnlyList<string> ListTrackConfigs(string acRoot, string trackId)
    {
        var trackDir = Path.Combine(acRoot, "content", "tracks", trackId);
        if (!Directory.Exists(trackDir))
        {
            return Array.Empty<string>();
        }

        // Standard AC layout structure: content/tracks/<id>/ui/<layout>/ui_track.json
        var uiDir = Path.Combine(trackDir, "ui");
        if (Directory.Exists(uiDir))
        {
            var uiLayouts = Directory.GetDirectories(uiDir)
                .Where(sub => File.Exists(Path.Combine(sub, "ui_track.json")))
                .Select(Path.GetFileName)
                .Where(name => !string.IsNullOrEmpty(name))
                .Cast<string>()
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (uiLayouts.Count > 0)
            {
                return uiLayouts;
            }

            if (File.Exists(Path.Combine(uiDir, "ui_track.json")))
            {
                return Array.Empty<string>();
            }
        }

        // Fallback for mods without ui/: look for models_<layout>.ini or subfolders containing data/
        var modelLayouts = Directory.EnumerateFiles(trackDir, "models_*.ini")
            .Select(Path.GetFileNameWithoutExtension)
            .Select(name => name?["models_".Length..])
            .Where(name => !string.IsNullOrEmpty(name))
            .Cast<string>()
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (modelLayouts.Count > 0)
        {
            return modelLayouts;
        }

        return Directory.GetDirectories(trackDir)
            .Where(sub => !NonLayoutTrackDirs.Contains(Path.GetFileName(sub))
                          && Directory.Exists(Path.Combine(sub, "data")))
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrEmpty(name))
            .Cast<string>()
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Lists all skin folder ids for a car, ordered alphabetically.
    /// </summary>
    public IReadOnlyList<string> ListCarSkins(string acRoot, string carId)
    {
        var skinsDir = Path.Combine(acRoot, "content", "cars", carId, "skins");
        if (!Directory.Exists(skinsDir))
        {
            return Array.Empty<string>();
        }

        return Directory.GetDirectories(skinsDir)
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrEmpty(name))
            .Cast<string>()
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Skins are the subfolders of the car folder. Returns empty string when no skin folders exist,
    /// so race.ini leaves SKIN= blank instead of passing a non-existent folder name.
    /// </summary>
    public string GetDefaultSkinId(string acRoot, string carId)
    {
        return ListCarSkins(acRoot, carId).FirstOrDefault() ?? string.Empty;
    }

    /// <summary>
    /// Lists all weather preset folders in content/weather, ordered alphabetically.
    /// </summary>
    public IReadOnlyList<string> ListWeathers(string acRoot)
    {
        var weatherDir = Path.Combine(acRoot, "content", "weather");
        if (!Directory.Exists(weatherDir))
        {
            return Array.Empty<string>();
        }

        return Directory.GetDirectories(weatherDir)
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrEmpty(name))
            .Cast<string>()
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Resolves an installed weather preset from content/weather, preferring "3_clear".
    /// </summary>
    public string GetDefaultWeatherId(string acRoot)
    {
        var weathers = ListWeathers(acRoot);
        if (weathers.Contains("3_clear", StringComparer.OrdinalIgnoreCase))
        {
            return "3_clear";
        }

        return weathers.FirstOrDefault() ?? "3_clear";
    }

    private enum ContentKind
    {
        Car,
        Track
    }

    private static IReadOnlyList<string> ListContentFolders(string acRoot, string category, ContentKind kind)
    {
        var dir = Path.Combine(acRoot, "content", category);
        if (!Directory.Exists(dir))
        {
            return Array.Empty<string>();
        }

        return Directory.GetDirectories(dir)
            .Where(sub => kind == ContentKind.Car ? IsCarFolder(sub) : IsTrackFolder(sub))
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

    private static bool IsTrackFolder(string trackDir)
    {
        return Directory.Exists(Path.Combine(trackDir, "ui"))
               || Directory.EnumerateFiles(trackDir, "*.kn5").Any()
               || Directory.EnumerateFiles(trackDir, "models*.ini").Any();
    }
}