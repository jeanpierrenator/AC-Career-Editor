using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AcCareerCore.Models;

namespace AcCareerCore.Services;

/// <summary>
/// Loads car and track metadata from ui_car.json / ui_track.json, resolves preview images,
/// and estimates dealership prices when no custom career catalog is active.
/// </summary>
public partial class AcCatalogService
{
    private static readonly JsonDocumentOptions LenientJsonOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    private readonly AcPathService _pathService;

    public AcCatalogService(AcPathService pathService)
    {
        _pathService = pathService;
    }

    public IReadOnlyList<CarInfo> LoadCarCatalog(string acRoot)
    {
        var carIds = _pathService.ListCars(acRoot);
        var catalog = new List<CarInfo>(carIds.Count);

        foreach (var carId in carIds)
        {
            catalog.Add(LoadCar(acRoot, carId));
        }

        return catalog
            .OrderBy(c => c.Price)
            .ThenBy(c => c.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public CarInfo LoadCar(string acRoot, string carId)
    {
        var skins = _pathService.ListCarSkins(acRoot, carId);
        var carDir = Path.Combine(acRoot, "content", "cars", carId);
        var uiDir = Path.Combine(carDir, "ui");
        var uiPath = Path.Combine(uiDir, "ui_car.json");

        var displayName = carId;
        var brand = string.Empty;
        var country = string.Empty;
        var carClass = "street";
        var bhpText = "-";
        int? bhp = null;
        var weightText = "-";
        int? weightKg = null;
        int? year = null;
        var tags = new List<string>();

        if (File.Exists(uiPath))
        {
            try
            {
                using var doc = ParseLenient(File.ReadAllText(uiPath));
                var root = doc.RootElement;

                var parsedName = GetString(root, "name");
                if (!string.IsNullOrWhiteSpace(parsedName))
                {
                    displayName = parsedName.Trim();
                }

                brand = GetString(root, "brand").Trim();
                country = GetString(root, "country").Trim();

                var parsedClass = GetString(root, "class").Trim();
                if (!string.IsNullOrWhiteSpace(parsedClass))
                {
                    carClass = parsedClass;
                }

                var parsedYear = TryGetInt(root, "year");
                if (parsedYear is >= 1880 and <= 2100)
                {
                    year = parsedYear;
                }

                if (root.TryGetProperty("tags", out var tagsEl) && tagsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var tagEl in tagsEl.EnumerateArray())
                    {
                        var tag = tagEl.ValueKind == JsonValueKind.String ? tagEl.GetString()?.Trim() : null;
                        if (!string.IsNullOrWhiteSpace(tag))
                        {
                            tags.Add(tag);
                        }
                    }
                }

                if (root.TryGetProperty("specs", out var specs) && specs.ValueKind == JsonValueKind.Object)
                {
                    var rawBhp = GetString(specs, "bhp").Trim();
                    if (!string.IsNullOrWhiteSpace(rawBhp))
                    {
                        bhpText = rawBhp;
                        var bhpNum = ExtractFirstNumber(rawBhp);
                        if (bhpNum.HasValue && bhpNum.Value > 0)
                        {
                            bhp = (int)Math.Round(bhpNum.Value);
                        }
                    }

                    var rawWeight = GetString(specs, "weight").Trim();
                    if (!string.IsNullOrWhiteSpace(rawWeight))
                    {
                        weightText = rawWeight;
                        var weightNum = ExtractFirstNumber(rawWeight);
                        if (weightNum.HasValue && weightNum.Value > 0)
                        {
                            weightKg = (int)Math.Round(weightNum.Value);
                        }
                    }
                }
            }
            catch
            {
                // Fall back to car folder id and default specs when a mod has unreadable ui_car.json.
            }
        }

        var drivetrain = InferDrivetrain(tags);
        var price = EstimatePrice(carId, carClass, bhpText);
        var badgePath = FindFirstExisting(
            Path.Combine(uiDir, "badge.png"),
            Path.Combine(uiDir, "badge.jpg"));
        var previewPath = ResolveCarPreviewImage(carDir, skins, badgePath);

        return new CarInfo
        {
            CarId = carId,
            DisplayName = displayName,
            Brand = brand,
            Country = country,
            CarClass = carClass,
            Drivetrain = drivetrain,
            BhpText = bhpText,
            Bhp = bhp,
            WeightText = weightText,
            WeightKg = weightKg,
            Year = year,
            Tags = tags,
            Price = price,
            AvailableSkins = skins,
            PreviewImagePath = previewPath,
            BadgeImagePath = badgePath
        };
    }

    public IReadOnlyList<TrackInfo> LoadTrackCatalog(string acRoot)
    {
        var trackIds = _pathService.ListTracks(acRoot);
        var list = new List<TrackInfo>();

        foreach (var trackId in trackIds)
        {
            var configs = _pathService.ListTrackConfigs(acRoot, trackId);
            if (configs.Count == 0)
            {
                list.Add(LoadTrackLayout(acRoot, trackId, string.Empty));
            }
            else
            {
                foreach (var configId in configs)
                {
                    list.Add(LoadTrackLayout(acRoot, trackId, configId));
                }
            }
        }

        return list
            .OrderBy(t => t.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(t => t.ConfigId, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public TrackInfo LoadTrackLayout(string acRoot, string trackId, string configId)
    {
        var trackDir = Path.Combine(acRoot, "content", "tracks", trackId);
        var uiDir = string.IsNullOrEmpty(configId)
            ? Path.Combine(trackDir, "ui")
            : Path.Combine(trackDir, "ui", configId);
        var uiPath = Path.Combine(uiDir, "ui_track.json");

        var displayName = string.IsNullOrEmpty(configId) ? trackId : $"{trackId} ({configId})";
        var country = string.Empty;
        var city = string.Empty;
        var lengthText = "-";
        int? pitBoxes = null;
        var tags = new List<string>();

        if (File.Exists(uiPath))
        {
            try
            {
                using var doc = ParseLenient(File.ReadAllText(uiPath));
                var root = doc.RootElement;

                var parsedName = GetString(root, "name");
                if (!string.IsNullOrWhiteSpace(parsedName))
                {
                    displayName = parsedName.Trim();
                }

                country = GetString(root, "country").Trim();
                city = GetString(root, "city").Trim();

                var rawLength = GetString(root, "length").Trim();
                if (!string.IsNullOrWhiteSpace(rawLength))
                {
                    lengthText = rawLength.Contains('m', StringComparison.OrdinalIgnoreCase) ? rawLength : $"{rawLength} m";
                }

                var rawPit = GetString(root, "pitboxes").Trim();
                var pitNum = ExtractFirstNumber(rawPit);
                if (pitNum.HasValue && pitNum.Value > 0)
                {
                    pitBoxes = (int)Math.Round(pitNum.Value);
                }

                if (root.TryGetProperty("tags", out var tagsEl) && tagsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var tagEl in tagsEl.EnumerateArray())
                    {
                        var tag = tagEl.ValueKind == JsonValueKind.String ? tagEl.GetString()?.Trim() : null;
                        if (!string.IsNullOrWhiteSpace(tag))
                        {
                            tags.Add(tag);
                        }
                    }
                }
            }
            catch
            {
                // Fall back to track folder id when a mod has unreadable ui_track.json.
            }
        }

        var previewPath = FindFirstExisting(
            Path.Combine(uiDir, "preview.png"),
            Path.Combine(uiDir, "preview.jpg"),
            Path.Combine(trackDir, "ui", "preview.png"),
            Path.Combine(trackDir, "ui", "preview.jpg"));

        var outlinePath = FindFirstExisting(
            Path.Combine(uiDir, "outline.png"),
            Path.Combine(trackDir, "ui", "outline.png"));

        return new TrackInfo
        {
            TrackId = trackId,
            ConfigId = configId,
            DisplayName = displayName,
            Country = country,
            City = city,
            LengthText = lengthText,
            PitBoxes = pitBoxes,
            Tags = tags,
            PreviewImagePath = previewPath,
            OutlineImagePath = outlinePath
        };
    }

    public static CareerCarEntry CreateCareerCarEntry(CarInfo info, CarAvailability availability = CarAvailability.NewAndAftermarket)
    {
        return new CareerCarEntry
        {
            CarId = info.CarId,
            DisplayName = info.DisplayName,
            Brand = info.Brand,
            Country = info.Country,
            CarClass = info.CarClass,
            Drivetrain = info.Drivetrain,
            Bhp = info.Bhp,
            WeightKg = info.WeightKg,
            Year = info.Year,
            Tags = info.Tags.ToList(),
            Price = info.Price,
            AftermarketPrice = null,
            Availability = availability
        };
    }

    private static string? ResolveCarPreviewImage(string carDir, IReadOnlyList<string> skins, string? badgePath)
    {
        var skinsDir = Path.Combine(carDir, "skins");
        foreach (var skin in skins)
        {
            var skinDir = Path.Combine(skinsDir, skin);
            var preview = FindFirstExisting(
                Path.Combine(skinDir, "preview.jpg"),
                Path.Combine(skinDir, "preview.png"),
                Path.Combine(skinDir, "preview.jpeg"));
            if (preview is not null)
            {
                return preview;
            }
        }

        return badgePath;
    }

    private static string? FindFirstExisting(params string[] paths)
    {
        foreach (var path in paths)
        {
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    private static string InferDrivetrain(IReadOnlyList<string> tags)
    {
        foreach (var tag in tags)
        {
            var lower = tag.Trim().ToLowerInvariant();
            if (lower is "fwd") return "FWD";
            if (lower is "rwd") return "RWD";
            if (lower is "awd" or "4wd") return "AWD";
        }

        return string.Empty;
    }

    private static JsonDocument ParseLenient(string json)
    {
        try
        {
            return JsonDocument.Parse(json, LenientJsonOptions);
        }
        catch (JsonException)
        {
            var sanitized = new StringBuilder(json.Length);
            foreach (var ch in json)
            {
                sanitized.Append(ch < ' ' ? ' ' : ch);
            }

            return JsonDocument.Parse(sanitized.ToString(), LenientJsonOptions);
        }
    }

    public static int EstimatePrice(string carId, string carClass, string bhpText)
    {
        var lowerClass = carClass.ToLowerInvariant();
        var lowerId = carId.ToLowerInvariant();

        var basePrice = 18_000;
        if (lowerClass.Contains("formula") || lowerClass.Contains("open") || lowerId.Contains("f1") || lowerId.Contains("formula"))
        {
            basePrice = 140_000;
        }
        else if (lowerClass.Contains("proto") || lowerClass.Contains("lmp"))
        {
            basePrice = 130_000;
        }
        else if (lowerClass.Contains("gt") || lowerId.Contains("gt3") || lowerId.Contains("gt2") || lowerId.Contains("gte"))
        {
            basePrice = 85_000;
        }
        else if (lowerClass.Contains("race") || lowerClass.Contains("cup") || lowerClass.Contains("touring"))
        {
            basePrice = 55_000;
        }
        else if (lowerClass.Contains("rally"))
        {
            basePrice = 42_000;
        }
        else if (lowerClass.Contains("drift"))
        {
            basePrice = 26_000;
        }

        var bhp = ExtractFirstNumber(bhpText);
        if (bhp.HasValue && bhp.Value > 0)
        {
            var bhpComponent = bhp.Value * 95.0;
            basePrice = (int)Math.Round(basePrice * 0.55 + bhpComponent);
        }

        var clamped = Math.Clamp(basePrice, 10_000, 500_000);
        return (int)(Math.Round(clamped / 500.0) * 500);
    }

    private static double? ExtractFirstNumber(string text)
    {
        var match = FirstNumberRegex().Match(text);
        if (!match.Success)
        {
            return null;
        }

        return double.TryParse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    private static string GetString(JsonElement element, string propertyName)
    {
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(propertyName, out var prop))
        {
            return prop.ValueKind == JsonValueKind.String ? prop.GetString() ?? string.Empty : prop.ToString();
        }

        return string.Empty;
    }

    private static int? TryGetInt(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(propertyName, out var prop))
        {
            return null;
        }

        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out var val))
        {
            return val;
        }

        if (prop.ValueKind == JsonValueKind.String)
        {
            var num = ExtractFirstNumber(prop.GetString() ?? string.Empty);
            return num.HasValue ? (int)Math.Round(num.Value) : null;
        }

        return null;
    }

    [GeneratedRegex(@"\d+(\.\d+)?")]
    private static partial Regex FirstNumberRegex();
}
