using System.IO;
using AcCareerCore.Models;

namespace AcCareerCore.Services;

/// <summary>
/// Orchestrates the non-destructive tuning pipeline:
/// stock cache -> junction clone -> deterministic data/ rebuild from cache -> patchers.
/// The stock car folder is only ever read, never written.
/// </summary>
public class TuningService
{
    public static string DefaultCacheRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "AcCareerLauncher", "tuning_cache");

    public static bool IsTuningCloneId(string carId)
        => carId.Contains("_career_", StringComparison.OrdinalIgnoreCase);

    public static string BuildCloneCarId(string baseCarId, int slot)
        => $"{baseCarId}_career_{slot}";

    public TuningApplyResult Apply(string acRoot, string baseCarId, TunedCarState desired, string? displayName = null)
    {
        var stockDir = Path.Combine(acRoot, "content", "cars", baseCarId);
        if (!Directory.Exists(stockDir))
        {
            return new TuningApplyResult(false, null, $"Stock car folder '{baseCarId}' not found.");
        }

        var cacheDir = AcdUnpacker.EnsureStockCache(acRoot, baseCarId, DefaultCacheRoot, out var cacheError);
        if (cacheDir is null)
        {
            return new TuningApplyResult(false, null, cacheError ?? $"Could not cache stock data for '{baseCarId}'.");
        }

        if (string.IsNullOrWhiteSpace(desired.CloneCarId))
        {
            desired.CloneCarId = BuildCloneCarId(baseCarId, PickSlot(acRoot, baseCarId));
        }

        var cloner = new CarCloner();
        var cloneInfo = cloner.Clone(acRoot, baseCarId, desired.CloneCarId, displayName);
        if (!cloneInfo.Success)
        {
            return new TuningApplyResult(false, null, cloneInfo.Error);
        }

        var cloneDir = Path.Combine(acRoot, "content", "cars", desired.CloneCarId);
        try
        {
            // Deterministic rebuild: wipe data/ and re-copy from the untouched stock cache.
            var cloneDataDir = Path.Combine(cloneDir, "data");
            if (Directory.Exists(cloneDataDir))
            {
                CarCloner.DeleteDirectoryTreeJunctionSafe(cloneDataDir);
            }

            Directory.CreateDirectory(cloneDataDir);
            AcdUnpacker.CopyDirectoryTree(cacheDir, cloneDataDir);

            IniLutPatcher.PatchEngine(cloneDataDir, desired.EngineStage);
            IniLutPatcher.PatchTurbo(cloneDataDir, desired.Turbo);
            IniLutPatcher.PatchGearbox(cloneDataDir, desired.Gearbox);
            IniLutPatcher.PatchWeight(cloneDataDir, desired.WeightReductionStage);
            IniLutPatcher.PatchTires(cloneDataDir, desired.Tires);
            IniLutPatcher.PatchRootSetupIni(cloneDir, cloneDataDir, desired.Turbo, desired.Gearbox);

            IniLutPatcher.RecomputeSpecs(cloneDataDir, Path.Combine(cloneDir, "ui", "ui_car.json"));

            desired.LastAppliedUtc = DateTime.UtcNow;
            return new TuningApplyResult(true, desired.CloneCarId, null);
        }
        catch (Exception ex)
        {
            return new TuningApplyResult(false, null, $"Failed to apply tuning to '{desired.CloneCarId}': {ex.Message}");
        }
    }

    public void ResetToStock(string acRoot, string cloneCarId)
    {
        if (!IsTuningCloneId(cloneCarId))
        {
            return;
        }

        new CarCloner().DeleteClone(acRoot, cloneCarId);
    }

    private static int PickSlot(string acRoot, string baseCarId)
    {
        var carsDir = Path.Combine(acRoot, "content", "cars");
        var prefix = BuildCloneCarId(baseCarId, 0)[..^1]; // "<base>_career_"
        var maxSlot = 0;

        if (Directory.Exists(carsDir))
        {
            foreach (var dir in Directory.EnumerateDirectories(carsDir))
            {
                var name = Path.GetFileName(dir);
                if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (int.TryParse(name[prefix.Length..], out var slot) && slot > maxSlot)
                {
                    maxSlot = slot;
                }
            }
        }

        return maxSlot + 1;
    }
}

public sealed record TuningApplyResult(bool Success, string? CloneCarId, string? Error);