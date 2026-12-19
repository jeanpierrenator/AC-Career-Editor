using System.IO;
using System.Text.Json;

namespace AcCareerCore.Services;

/// <summary>
/// Shared user settings persisted in %AppData%/AcCareerLauncher/settings.json
/// so both AcCareerLauncher and AcCareerEditor remember the AC folder and active career pack.
/// </summary>
public class AppSettings
{
    public string? AcRootPath { get; set; }
    public string? LastCareerPath { get; set; }

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "AcCareerLauncher",
        "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new AppSettings();
            }
        }
        catch
        {
            // Corrupt or unreadable settings: fall back to defaults.
        }

        return new AppSettings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
