using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AcCareerCore.Models;

namespace AcCareerCore.Services;

/// <summary>
/// Creates, loads, saves, and validates career pack folders containing career.json, cars.json,
/// championships/*.json, and the per-career save.json.
/// </summary>
public partial class CareerPackageService
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new JsonStringEnumConverter() }
    };

    public LoadedCareerPackage CreateNew(string folderPath, string name, string author = "", int startingCredits = 30_000)
    {
        Directory.CreateDirectory(folderPath);
        Directory.CreateDirectory(Path.Combine(folderPath, "championships"));

        var manifest = new CareerManifest
        {
            Id = Slugify(name, "custom_career"),
            Name = string.IsNullOrWhiteSpace(name) ? "Custom Career" : name.Trim(),
            Author = author.Trim(),
            Description = "Custom Assetto Corsa career pack.",
            Version = "1.0.0",
            StartingCredits = Math.Max(0, startingCredits),
            CarsFile = "cars.json",
            SaveFile = "save.json",
            Championships = new List<string>()
        };

        var package = new LoadedCareerPackage
        {
            FolderPath = folderPath,
            Manifest = manifest,
            CarList = new CarListFile(),
            Championships = new List<ChampionshipFileEntry>()
        };

        SaveAll(package);
        return package;
    }

    public LoadedCareerPackage Load(string folderPath)
    {
        var manifestPath = Path.Combine(folderPath, "career.json");
        if (!File.Exists(manifestPath))
        {
            throw new FileNotFoundException($"No career.json found in '{folderPath}'.", manifestPath);
        }

        var manifest = JsonSerializer.Deserialize<CareerManifest>(File.ReadAllText(manifestPath), JsonOptions)
                       ?? throw new InvalidDataException($"Failed to parse '{manifestPath}'.");

        manifest.CarsFile = string.IsNullOrWhiteSpace(manifest.CarsFile) ? "cars.json" : manifest.CarsFile;
        manifest.SaveFile = string.IsNullOrWhiteSpace(manifest.SaveFile) ? "save.json" : manifest.SaveFile;
        manifest.Championships ??= new List<string>();

        var carsPath = Path.Combine(folderPath, manifest.CarsFile);
        CarListFile carList;
        if (File.Exists(carsPath))
        {
            carList = JsonSerializer.Deserialize<CarListFile>(File.ReadAllText(carsPath), JsonOptions) ?? new CarListFile();
            carList.Cars ??= new List<CareerCarEntry>();
        }
        else
        {
            carList = new CarListFile();
        }

        var championships = new List<ChampionshipFileEntry>();
        foreach (var relPath in manifest.Championships)
        {
            if (string.IsNullOrWhiteSpace(relPath))
            {
                continue;
            }

            var fullPath = Path.Combine(folderPath, NormalizeRelativePath(relPath));
            if (!File.Exists(fullPath))
            {
                continue;
            }

            var def = JsonSerializer.Deserialize<ChampionshipDefinition>(File.ReadAllText(fullPath), JsonOptions);
            if (def is not null)
            {
                NormalizeChampionship(def);
                championships.Add(new ChampionshipFileEntry
                {
                    RelativePath = relPath.Replace('\\', '/'),
                    Definition = def
                });
            }
        }

        return new LoadedCareerPackage
        {
            FolderPath = folderPath,
            Manifest = manifest,
            CarList = carList,
            Championships = championships
        };
    }

    public void SaveAll(LoadedCareerPackage package)
    {
        Directory.CreateDirectory(package.FolderPath);
        Directory.CreateDirectory(Path.Combine(package.FolderPath, "championships"));

        package.Manifest.Championships = package.Championships
            .Select(c => c.RelativePath.Replace('\\', '/'))
            .ToList();

        SaveManifest(package);
        SaveCarList(package);

        foreach (var entry in package.Championships)
        {
            SaveChampionship(package.FolderPath, entry);
        }
    }

    public void SaveManifest(LoadedCareerPackage package)
    {
        Directory.CreateDirectory(package.FolderPath);
        package.Manifest.Championships = package.Championships
            .Select(c => c.RelativePath.Replace('\\', '/'))
            .ToList();

        File.WriteAllText(
            package.ManifestPath,
            JsonSerializer.Serialize(package.Manifest, JsonOptions));
    }

    public void SaveCarList(LoadedCareerPackage package)
    {
        var dir = Path.GetDirectoryName(package.CarsPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllText(
            package.CarsPath,
            JsonSerializer.Serialize(package.CarList, JsonOptions));
    }

    public void SaveChampionship(string careerFolderPath, ChampionshipFileEntry entry)
    {
        var fullPath = Path.Combine(careerFolderPath, NormalizeRelativePath(entry.RelativePath));
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllText(
            fullPath,
            JsonSerializer.Serialize(entry.Definition, JsonOptions));
    }

    public ChampionshipFileEntry AddChampionship(LoadedCareerPackage package, string name)
    {
        var baseSlug = Slugify(name, "championship");
        var slug = baseSlug;
        var counter = 2;
        while (package.Championships.Any(c =>
                   string.Equals(c.Definition.Id, slug, StringComparison.OrdinalIgnoreCase)
                   || string.Equals(c.RelativePath, $"championships/{slug}.json", StringComparison.OrdinalIgnoreCase)))
        {
            slug = $"{baseSlug}_{counter++}";
        }

        var entry = new ChampionshipFileEntry
        {
            RelativePath = $"championships/{slug}.json",
            Definition = new ChampionshipDefinition
            {
                Id = slug,
                Name = string.IsNullOrWhiteSpace(name) ? "New Championship" : name.Trim(),
                Category = "Beginner",
                Difficulty = 1,
                Races = new List<ChampionshipRace>()
            }
        };

        package.Championships.Add(entry);
        return entry;
    }

    public void RemoveChampionship(LoadedCareerPackage package, ChampionshipFileEntry entry, bool deleteFile = true)
    {
        package.Championships.Remove(entry);
        if (deleteFile)
        {
            var fullPath = Path.Combine(package.FolderPath, NormalizeRelativePath(entry.RelativePath));
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }
        }
    }

    public static IReadOnlyList<string> Validate(
        LoadedCareerPackage package,
        ISet<string>? installedCarIds = null,
        ISet<string>? installedTrackKeys = null)
    {
        var issues = new List<string>();
        var careerCarIds = new HashSet<string>(
            package.CarList.Cars.Select(c => c.CarId),
            StringComparer.OrdinalIgnoreCase);

        foreach (var car in package.CarList.Cars)
        {
            if (string.IsNullOrWhiteSpace(car.CarId))
            {
                issues.Add("Car list contains an entry with an empty carId.");
                continue;
            }

            if (installedCarIds is not null && !installedCarIds.Contains(car.CarId))
            {
                issues.Add($"Car '{car.CarId}' is not installed in the selected Assetto Corsa folder.");
            }
        }

        foreach (var champ in package.Championships)
        {
            var def = champ.Definition;
            if (def.Races.Count == 0)
            {
                issues.Add($"Championship '{def.Name}' has no races.");
            }

            foreach (var prizeId in def.PrizeCar.CarIds)
            {
                if (!careerCarIds.Contains(prizeId))
                {
                    issues.Add($"Championship '{def.Name}' prize car '{prizeId}' is not in cars.json.");
                }
            }

            foreach (var race in def.Races)
            {
                if (string.IsNullOrWhiteSpace(race.TrackId))
                {
                    issues.Add($"Championship '{def.Name}' / '{race.Name}' has no track selected.");
                }
                else if (installedTrackKeys is not null)
                {
                    var key = string.IsNullOrEmpty(race.TrackConfigId)
                        ? race.TrackId
                        : $"{race.TrackId}/{race.TrackConfigId}";
                    if (!installedTrackKeys.Contains(key))
                    {
                        issues.Add($"Track '{key}' in '{def.Name}' / '{race.Name}' is not installed.");
                    }
                }
            }
        }

        return issues;
    }

    public static string Slugify(string? input, string fallback)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return fallback;
        }

        var lower = input.Trim().ToLowerInvariant();
        var replaced = SlugRegex().Replace(lower, "_").Trim('_');
        return string.IsNullOrWhiteSpace(replaced) ? fallback : replaced;
    }

    private static string NormalizeRelativePath(string relativePath)
    {
        return relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
    }

    private static void NormalizeChampionship(ChampionshipDefinition def)
    {
        def.EntryConditions ??= new RaceEntryConditions();
        def.PrizeMoney ??= new ChampionshipPrizeMoney();
        def.PrizeCar ??= new PrizeCarConfig();
        def.Races ??= new List<ChampionshipRace>();
        foreach (var race in def.Races)
        {
            race.OpponentCarIds ??= new List<string>();
            race.Payouts ??= new RacePayoutConfig();
        }
    }

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex SlugRegex();
}
