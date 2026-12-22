using System.IO;
using System.IO.Compression;

namespace AcCareerCore.Services;

/// <summary>
/// Decrypts Assetto Corsa data.acd archives and maintains a per-car stock snapshot cache
/// so tuning clones can always be rebuilt deterministically from untouched stock data.
/// </summary>
public static class AcdUnpacker
{
    /// <summary>
    /// AC standard ACD encryption is a whole-file XOR with the repeating lowercase car folder name;
    /// the decrypted payload is a plain ZIP archive of the data files.
    /// </summary>
    public static bool TryDecryptAcd(string acdPath, string outputDir, string carId, out string? error)
    {
        error = null;

        try
        {
            var bytes = File.ReadAllBytes(acdPath);
            if (bytes.Length == 0)
            {
                error = "ACD file is empty.";
                return false;
            }

            var plain = LooksLikeZip(bytes) ? bytes : XorDecrypt(bytes, carId);
            if (!LooksLikeZip(plain))
            {
                // Sanity check failed: not a readable archive even after XOR decryption.
                error = "ACD did not decrypt to a readable archive (possibly re-encrypted by a mod tool).";
                return false;
            }

            Directory.CreateDirectory(outputDir);
            ExtractZip(plain, outputDir);
            return true;
        }
        catch (Exception ex)
        {
            error = $"Failed to decrypt '{Path.GetFileName(acdPath)}': {ex.Message}";
            return false;
        }
    }

    /// <summary>
    /// Returns the stock data snapshot folder for a car, caching it once under
    /// &lt;cacheRoot&gt;/&lt;baseCarId&gt; (physical data/ copy or decrypted data.acd).
    /// </summary>
    public static string? EnsureStockCache(string acRoot, string baseCarId, string cacheRoot, out string? error)
    {
        error = null;
        var cacheDir = Path.Combine(cacheRoot, baseCarId);

        if (Directory.Exists(cacheDir) && Directory.EnumerateFiles(cacheDir, "*", SearchOption.AllDirectories).Any())
        {
            return cacheDir;
        }

        var carDir = Path.Combine(acRoot, "content", "cars", baseCarId);
        var stockDataDir = Path.Combine(carDir, "data");
        var acdPath = Path.Combine(carDir, "data.acd");

        try
        {
            if (Directory.Exists(stockDataDir))
            {
                CopyDirectoryTree(stockDataDir, cacheDir);
                return cacheDir;
            }

            if (File.Exists(acdPath))
            {
                if (TryDecryptAcd(acdPath, cacheDir, baseCarId, out var decryptError))
                {
                    return cacheDir;
                }

                error = decryptError;
                CleanupPartialCache(cacheDir);
                return null;
            }

            error = $"No data folder or data.acd found for '{baseCarId}'.";
            return null;
        }
        catch (Exception ex)
        {
            error = $"Failed to cache stock data for '{baseCarId}': {ex.Message}";
            CleanupPartialCache(cacheDir);
            return null;
        }
    }

    private static byte[] XorDecrypt(byte[] data, string carId)
    {
        var key = System.Text.Encoding.ASCII.GetBytes(carId.ToLowerInvariant());
        if (key.Length == 0)
        {
            return data;
        }

        for (var i = 0; i < data.Length; i++)
        {
            data[i] ^= key[i % key.Length];
        }

        return data;
    }

    private static bool LooksLikeZip(byte[] data)
        => data.Length > 3 && data[0] == (byte)'P' && data[1] == (byte)'K' && data[2] == 0x03 && data[3] == 0x04;

    private static void ExtractZip(byte[] zipBytes, string outputDir)
    {
        var fullOutput = Path.GetFullPath(outputDir);

        using var archive = new ZipArchive(new MemoryStream(zipBytes), ZipArchiveMode.Read);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
            {
                continue;
            }

            var targetPath = Path.GetFullPath(Path.Combine(fullOutput, entry.FullName));
            if (!targetPath.StartsWith(fullOutput + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                // Zip-slip guard: never write outside the output directory.
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
            entry.ExtractToFile(targetPath, overwrite: true);
        }
    }

    internal static void CopyDirectoryTree(string sourceDir, string targetDir)
    {
        Directory.CreateDirectory(targetDir);
        foreach (var file in Directory.EnumerateFiles(sourceDir))
        {
            File.Copy(file, Path.Combine(targetDir, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var sub in Directory.EnumerateDirectories(sourceDir))
        {
            CopyDirectoryTree(sub, Path.Combine(targetDir, Path.GetFileName(sub)));
        }
    }

    private static void CleanupPartialCache(string cacheDir)
    {
        try
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup only.
        }
    }
}