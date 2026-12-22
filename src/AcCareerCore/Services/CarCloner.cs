using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AcCareerCore.Services;

/// <summary>
/// Creates non-destructive career clones of stock car folders:
/// heavy read-only subfolders become NTFS junctions, root files hardlinks (File.Copy fallback),
/// and ui/ + setup.ini are physical copies so they can be edited without touching stock.
/// data/ is never copied here; TuningService rebuilds it from the stock cache.
/// </summary>
public class CarCloner
{
    private const string CloneMarkerFileName = ".career_clone";

    // data/ is rebuilt from the stock cache on every apply; ui/ is physically copied so it can be edited.
    private static readonly HashSet<string> NonJunctionSubDirs = new(StringComparer.OrdinalIgnoreCase) { "data", "ui" };

    public CarCloneInfo Clone(string acRoot, string baseCarId, string cloneCarId, string? displayName = null)
    {
        var srcDir = Path.Combine(acRoot, "content", "cars", baseCarId);
        var dstDir = Path.Combine(acRoot, "content", "cars", cloneCarId);

        if (!Directory.Exists(srcDir))
        {
            return new CarCloneInfo(false, $"Stock car folder '{baseCarId}' not found.");
        }

        if (Directory.Exists(dstDir))
        {
            var markerPath = Path.Combine(dstDir, CloneMarkerFileName);
            if (File.Exists(markerPath)
                && !string.Equals(File.ReadAllText(markerPath).Trim(), baseCarId, StringComparison.OrdinalIgnoreCase))
            {
                return new CarCloneInfo(false, $"Clone folder '{cloneCarId}' already exists for a different car.");
            }

            return new CarCloneInfo(true, null);
        }

        try
        {
            Directory.CreateDirectory(dstDir);

            foreach (var src in Directory.EnumerateDirectories(srcDir))
            {
                var subDirName = Path.GetFileName(src);
                if (NonJunctionSubDirs.Contains(subDirName))
                {
                    continue;
                }

                var dst = Path.Combine(dstDir, subDirName);
                if (!NativeLinkInterop.TryCreateDirectoryJunction(dst, src))
                {
                    AcdUnpacker.CopyDirectoryTree(src, dst);
                }
            }

            foreach (var file in Directory.EnumerateFiles(srcDir))
            {
                var fileName = Path.GetFileName(file);
                if (string.Equals(fileName, "data.acd", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var dstFile = Path.Combine(dstDir, fileName);
                if (IsPhysicallyCopiedRootFile(fileName))
                {
                    // setup.ini is patched in-game-tunable ranges; a hardlink would write through to stock.
                    File.Copy(file, dstFile, overwrite: true);
                }
                else if (!NativeLinkInterop.TryCreateHardLink(dstFile, file))
                {
                    File.Copy(file, dstFile, overwrite: true);
                }
            }

            var srcUi = Path.Combine(srcDir, "ui");
            if (Directory.Exists(srcUi))
            {
                AcdUnpacker.CopyDirectoryTree(srcUi, Path.Combine(dstDir, "ui"));
            }

            UiCarJson.TryUpdate(
                Path.Combine(dstDir, "ui", "ui_car.json"),
                string.IsNullOrWhiteSpace(displayName) ? $"{baseCarId} (Career)" : displayName);

            File.WriteAllText(Path.Combine(dstDir, CloneMarkerFileName), baseCarId);
            return new CarCloneInfo(true, null);
        }
        catch (Exception ex)
        {
            DeleteDirectoryTreeJunctionSafe(dstDir);
            return new CarCloneInfo(false, $"Failed to clone '{baseCarId}' to '{cloneCarId}': {ex.Message}");
        }
    }

    public void DeleteClone(string acRoot, string cloneCarId)
    {
        var dstDir = Path.Combine(acRoot, "content", "cars", cloneCarId);
        if (Directory.Exists(dstDir))
        {
            DeleteDirectoryTreeJunctionSafe(dstDir);
        }
    }

    /// <summary>
    /// Deletes a directory tree without ever recursing into reparse points (junctions/symlinks),
    /// so stock files behind junctions can never be deleted through a clone.
    /// </summary>
    public static void DeleteDirectoryTreeJunctionSafe(string dir)
    {
        if (!Directory.Exists(dir))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(dir))
        {
            File.Delete(file);
        }

        foreach (var sub in Directory.EnumerateDirectories(dir))
        {
            if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0)
            {
                Directory.Delete(sub, recursive: false);
            }
            else
            {
                DeleteDirectoryTreeJunctionSafe(sub);
            }
        }

        Directory.Delete(dir, recursive: false);
    }

    private static bool IsPhysicallyCopiedRootFile(string fileName)
        => string.Equals(fileName, "setup.ini", StringComparison.OrdinalIgnoreCase);
}

public sealed record CarCloneInfo(bool Success, string? Error);

/// <summary>
/// Lenient read/modify/write helper for a car's ui/ui_car.json (name + specs strings).
/// </summary>
public static class UiCarJson
{
    private static readonly JsonDocumentOptions LenientDocumentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    public static bool TryUpdate(string uiCarPath, string? displayName = null, string? bhpText = null, string? torqueText = null, string? weightText = null)
    {
        if (!File.Exists(uiCarPath))
        {
            return false;
        }

        try
        {
            var root = JsonNode.Parse(File.ReadAllText(uiCarPath), documentOptions: LenientDocumentOptions);
            if (root is not JsonObject obj)
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(displayName))
            {
                obj["name"] = displayName;
            }

            if (!string.IsNullOrWhiteSpace(bhpText) || !string.IsNullOrWhiteSpace(torqueText) || !string.IsNullOrWhiteSpace(weightText))
            {
                if (obj["specs"] is not JsonObject specs)
                {
                    specs = new JsonObject();
                    obj["specs"] = specs;
                }

                if (!string.IsNullOrWhiteSpace(bhpText))
                {
                    specs["bhp"] = bhpText;
                }

                if (!string.IsNullOrWhiteSpace(torqueText))
                {
                    specs["torque"] = torqueText;
                }

                if (!string.IsNullOrWhiteSpace(weightText))
                {
                    specs["weight"] = weightText;
                }
            }

            File.WriteAllText(uiCarPath, obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            return true;
        }
        catch
        {
            // Unreadable/unwritable ui_car.json: leave the stock file untouched.
            return false;
        }
    }
}