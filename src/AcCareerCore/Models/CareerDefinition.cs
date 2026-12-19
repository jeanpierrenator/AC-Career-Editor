using System.Text.Json.Serialization;

namespace AcCareerCore.Models;

/// <summary>
/// Defines where a player can obtain a car in the career.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CarAvailability
{
    NewOnly,
    AftermarketOnly,
    NewAndAftermarket,
    PrizeOnly
}

/// <summary>
/// Defines how a championship awards a prize car.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PrizeCarMode
{
    None,
    Single,
    Random
}

/// <summary>
/// Root career manifest stored as career.json in a career folder.
/// Designed to be clean, readable, and easy for AI agents or humans to edit directly.
/// </summary>
public class CareerManifest
{
    public int SchemaVersion { get; set; } = 1;
    public string Id { get; set; } = "custom_career";
    public string Name { get; set; } = "Custom Career";
    public string Author { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Version { get; set; } = "1.0.0";
    public int StartingCredits { get; set; } = 30_000;
    public string? StarterCarId { get; set; }
    public string CarsFile { get; set; } = "cars.json";
    public string SaveFile { get; set; } = "save.json";
    /// <summary>
    /// Relative paths to championship JSON files (e.g. "championships/british_cup.json").
    /// </summary>
    public List<string> Championships { get; set; } = new();
}

/// <summary>
/// Root wrapper stored as cars.json in a career folder.
/// </summary>
public class CarListFile
{
    public int SchemaVersion { get; set; } = 1;
    public List<CareerCarEntry> Cars { get; set; } = new();
}

/// <summary>
/// A single car included in a career pack, with pricing and acquisition rules.
/// </summary>
public class CareerCarEntry
{
    public const double DefaultAftermarketPriceRatio = 0.70;

    public required string CarId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string Brand { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public string CarClass { get; set; } = "street";
    public string Drivetrain { get; set; } = string.Empty;
    public int? Bhp { get; set; }
    public int? WeightKg { get; set; }
    public int? Year { get; set; }
    public List<string> Tags { get; set; } = new();

    /// <summary>
    /// Base / new dealership price in credits.
    /// </summary>
    public int Price { get; set; } = 20_000;

    /// <summary>
    /// Optional explicit aftermarket (used) price. When null, defaults to 70% of Price.
    /// </summary>
    public int? AftermarketPrice { get; set; }

    public CarAvailability Availability { get; set; } = CarAvailability.NewAndAftermarket;
    public string Notes { get; set; } = string.Empty;

    [JsonIgnore]
    public int EffectiveAftermarketPrice => AftermarketPrice.HasValue && AftermarketPrice.Value > 0
        ? AftermarketPrice.Value
        : Math.Max(500, (int)(Math.Round((Price * DefaultAftermarketPriceRatio) / 50.0) * 50));

    [JsonIgnore]
    public bool CanBuyNew => Availability is CarAvailability.NewOnly or CarAvailability.NewAndAftermarket;

    [JsonIgnore]
    public bool CanBuyAftermarket => Availability is CarAvailability.AftermarketOnly or CarAvailability.NewAndAftermarket;
}

/// <summary>
/// A championship stored in its own file (e.g. championships/british_cup.json).
/// </summary>
public class ChampionshipDefinition
{
    public int SchemaVersion { get; set; } = 1;
    public string Id { get; set; } = "new_championship";
    public string Name { get; set; } = "New Championship";
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = "Beginner";
    public int Difficulty { get; set; } = 1;
    public RaceEntryConditions EntryConditions { get; set; } = new();
    public ChampionshipPrizeMoney PrizeMoney { get; set; } = new();
    public PrizeCarConfig PrizeCar { get; set; } = new();
    public List<ChampionshipRace> Races { get; set; } = new();
}

/// <summary>
/// Eligibility rules controlling which cars can enter a championship or race.
/// Empty lists and null numbers mean "no restriction".
/// </summary>
public class RaceEntryConditions
{
    public List<string> AllowedCountries { get; set; } = new();
    public List<string> AllowedBrands { get; set; } = new();
    public List<string> AllowedClasses { get; set; } = new();
    public List<string> AllowedDrivetrains { get; set; } = new();
    public List<string> RequiredTags { get; set; } = new();
    public List<string> AllowedCarIds { get; set; } = new();
    public List<string> ExcludedCarIds { get; set; } = new();
    public int? MinBhp { get; set; }
    public int? MaxBhp { get; set; }
    public int? MinWeightKg { get; set; }
    public int? MaxWeightKg { get; set; }
    public int? MinYear { get; set; }
    public int? MaxYear { get; set; }

    [JsonIgnore]
    public bool HasAnyRestriction =>
        AllowedCountries.Count > 0
        || AllowedBrands.Count > 0
        || AllowedClasses.Count > 0
        || AllowedDrivetrains.Count > 0
        || RequiredTags.Count > 0
        || AllowedCarIds.Count > 0
        || ExcludedCarIds.Count > 0
        || MinBhp.HasValue
        || MaxBhp.HasValue
        || MinWeightKg.HasValue
        || MaxWeightKg.HasValue
        || MinYear.HasValue
        || MaxYear.HasValue;
}

public class ChampionshipPrizeMoney
{
    public int First { get; set; } = 10_000;
    public int Second { get; set; } = 6_000;
    public int Third { get; set; } = 3_500;

    public int GetForStanding(int position) => position switch
    {
        1 => First,
        2 => Second,
        3 => Third,
        _ => 0
    };
}

public class PrizeCarConfig
{
    public PrizeCarMode Mode { get; set; } = PrizeCarMode.None;
    public List<string> CarIds { get; set; } = new();
    /// <summary>
    /// Minimum final championship standing required to earn the prize car (1 = Champion).
    /// </summary>
    public int MinPosition { get; set; } = 1;
    /// <summary>
    /// When false and Mode is Random, prefers cars the player does not already own.
    /// </summary>
    public bool AllowDuplicate { get; set; } = false;
}

public class RacePayoutConfig
{
    public int First { get; set; } = 5_000;
    public int Second { get; set; } = 3_250;
    public int Third { get; set; } = 2_250;
    public int Fourth { get; set; } = 1_500;
    public int Fifth { get; set; } = 1_000;
    public int Other { get; set; } = 500;
    public int FastestLapBonus { get; set; } = 750;

    public int GetForPosition(int position) => position switch
    {
        1 => First,
        2 => Second,
        3 => Third,
        4 => Fourth,
        5 => Fifth,
        _ => Other
    };
}

/// <summary>
/// A single race event inside a championship.
/// </summary>
public class ChampionshipRace
{
    public string Id { get; set; } = "race_1";
    public string Name { get; set; } = "Race 1";
    public string TrackId { get; set; } = string.Empty;
    public string TrackConfigId { get; set; } = string.Empty;
    public int Laps { get; set; } = 3;
    /// <summary>
    /// Player starting grid slot (1 = P1 / pole, up to 1 + AiCount).
    /// </summary>
    public int StartingPosition { get; set; } = 8;
    public int AiCount { get; set; } = 7;
    public int AiLevel { get; set; } = 85;
    public int AiAggression { get; set; } = 25;
    /// <summary>
    /// Pool of potential AI opponent car IDs. Empty = same model as the player car.
    /// </summary>
    public List<string> OpponentCarIds { get; set; } = new();
    public string WeatherId { get; set; } = "3_clear";
    /// <summary>
    /// Time of day in 24-hour "HH:mm" format (e.g. "14:00"). Converted to AC SUN_ANGLE unless SunAngle is set.
    /// </summary>
    public string TimeOfDay { get; set; } = "14:00";
    /// <summary>
    /// Optional explicit Assetto Corsa SUN_ANGLE (-80 to 80). Null = derived from TimeOfDay.
    /// </summary>
    public int? SunAngle { get; set; }
    public double TimeMultiplier { get; set; } = 1.0;
    public int AmbientTempC { get; set; } = 20;
    public int RoadTempC { get; set; } = 26;
    public int WindSpeedMinKmh { get; set; } = 0;
    public int WindSpeedMaxKmh { get; set; } = 0;
    public int WindDirectionDeg { get; set; } = 0;
    public int TrackGripPercent { get; set; } = 98;
    public RacePayoutConfig Payouts { get; set; } = new();
    /// <summary>
    /// Optional per-race entry conditions override. Null inherits the championship EntryConditions.
    /// </summary>
    public RaceEntryConditions? OverrideEntryConditions { get; set; }
}

/// <summary>
/// Loaded in-memory career package combining manifest, car list, and championship definitions.
/// </summary>
public class LoadedCareerPackage
{
    public required string FolderPath { get; init; }
    public required CareerManifest Manifest { get; set; }
    public required CarListFile CarList { get; set; }
    public List<ChampionshipFileEntry> Championships { get; set; } = new();

    public string ManifestPath => System.IO.Path.Combine(FolderPath, "career.json");
    public string CarsPath => System.IO.Path.Combine(FolderPath, Manifest.CarsFile);
    public string SavePath => System.IO.Path.Combine(FolderPath, Manifest.SaveFile);
}

public class ChampionshipFileEntry
{
    public required string RelativePath { get; set; }
    public required ChampionshipDefinition Definition { get; set; }
}
