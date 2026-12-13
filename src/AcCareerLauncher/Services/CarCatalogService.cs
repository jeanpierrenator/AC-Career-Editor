using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AcCareerLauncher.Models;

namespace AcCareerLauncher.Services;

/// <summary>
/// Loads car metadata from content/cars/*/ui/ui_car.json and computes dealership prices.
/// </summary>
public partial class CarCatalogService
{
    private static readonly JsonDocumentOptions LenientJsonOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    private readonly AcPathService _pathService;

    public CarCatalogService(AcPathService pathService)
    {
        _pathService = pathService;
    }

    public IReadOnlyList<CarInfo> LoadCatalog(string acRoot)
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
        var uiPath = Path.Combine(acRoot, "content", "cars", carId, "ui", "ui_car.json");

        var displayName = carId;
        var brand = string.Empty;
        var carClass = "street";
        var bhpText = "-";
        var weightText = "-";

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

                var parsedClass = GetString(root, "class").Trim();
                if (!string.IsNullOrWhiteSpace(parsedClass))
                {
                    carClass = parsedClass;
                }

                if (root.TryGetProperty("specs", out var specs) && specs.ValueKind == JsonValueKind.Object)
                {
                    var rawBhp = GetString(specs, "bhp").Trim();
                    if (!string.IsNullOrWhiteSpace(rawBhp))
                    {
                        bhpText = rawBhp;
                    }

                    var rawWeight = GetString(specs, "weight").Trim();
                    if (!string.IsNullOrWhiteSpace(rawWeight))
                    {
                        weightText = rawWeight;
                    }
                }
            }
            catch
            {
                // Fall back to car folder id and default specs when a mod has unreadable ui_car.json.
            }
        }

        var price = EstimatePrice(carId, carClass, bhpText);

        return new CarInfo
        {
            CarId = carId,
            DisplayName = displayName,
            Brand = brand,
            CarClass = carClass,
            BhpText = bhpText,
            WeightText = weightText,
            Price = price,
            AvailableSkins = skins
        };
    }

    private static JsonDocument ParseLenient(string json)
    {
        try
        {
            return JsonDocument.Parse(json, LenientJsonOptions);
        }
        catch (JsonException)
        {
            // Older AC mods sometimes contain raw control characters (newlines/tabs) inside ui_car.json strings.
            var sanitized = new StringBuilder(json.Length);
            foreach (var ch in json)
            {
                sanitized.Append(ch < ' ' ? ' ' : ch);
            }

            return JsonDocument.Parse(sanitized.ToString(), LenientJsonOptions);
        }
    }

    private static int EstimatePrice(string carId, string carClass, string bhpText)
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

    [GeneratedRegex(@"\d+(\.\d+)?")]
    private static partial Regex FirstNumberRegex();
}
