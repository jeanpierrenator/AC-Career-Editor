using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media.Imaging;

namespace AcCareerEditor.Services;

/// <summary>
/// Loads and caches AC car/track preview images at thumbnail resolution without locking files on disk.
/// </summary>
public class ImageLoaderService
{
    private readonly ConcurrentDictionary<string, BitmapImage?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public BitmapImage? LoadThumbnail(string? filePath, int decodePixelWidth = 220)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return null;
        }

        var key = $"{filePath}|{decodePixelWidth}";
        return _cache.GetOrAdd(key, _ => LoadInternal(filePath, decodePixelWidth));
    }

    public void Clear() => _cache.Clear();

    private static BitmapImage? LoadInternal(string filePath, int decodePixelWidth)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.DecodePixelWidth = decodePixelWidth;
            bmp.UriSource = new Uri(filePath, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}
