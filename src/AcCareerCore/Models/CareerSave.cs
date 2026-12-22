namespace AcCareerCore.Models;

/// <summary>
/// Persistent player career state stored per career in &lt;careerFolder&gt;/save.json
/// (or %AppData%/AcCareerLauncher/career.json in legacy standalone mode).
/// </summary>
public class CareerProfile
{
    public const int DefaultStartingCredits = 30_000;

    public string? CareerId { get; set; }
    public string DriverName { get; set; } = "Player";
    public int Credits { get; set; } = DefaultStartingCredits;
    public int RacesCompleted { get; set; }
    public int Wins { get; set; }
    public int Podiums { get; set; }
    public int TotalEarnings { get; set; }
    public List<OwnedCar> OwnedCars { get; set; } = new();
    public List<CareerRaceRecord> RaceHistory { get; set; } = new();
    public Dictionary<string, ChampionshipProgress> ChampionshipProgress { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public class OwnedCar
{
    public required string CarId { get; set; }
    public string PreferredSkinId { get; set; } = string.Empty;
    public int PurchasePrice { get; set; }
    public string AcquiredFrom { get; set; } = "Dealership";
    public DateTime PurchasedAtUtc { get; set; } = DateTime.UtcNow;
    public int Races { get; set; }
    public int Wins { get; set; }
    public int? BestFinish { get; set; }
    /// <summary>
    /// Active tuning configuration (null = stock car, no clone folder).
    /// </summary>
    public TunedCarState? Tuning { get; set; }
}

public class ChampionshipProgress
{
    public string ChampionshipId { get; set; } = string.Empty;
    public int Attempts { get; set; }
    public int Completions { get; set; }
    public int? BestStanding { get; set; }
    public bool PrizeCarAwarded { get; set; }
    public List<string> PrizeCarsWon { get; set; } = new();
    /// <summary>
    /// Active in-progress run state (null when not currently entered in this championship).
    /// </summary>
    public ActiveChampionshipRun? ActiveRun { get; set; }
}

public class ActiveChampionshipRun
{
    public string CarId { get; set; } = string.Empty;
    public int NextRaceIndex { get; set; }
    public int PlayerPoints { get; set; }
    public Dictionary<string, int> AiPoints { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<ChampionshipRaceStanding> CompletedRaces { get; set; } = new();
}

public class ChampionshipRaceStanding
{
    public string RaceId { get; set; } = string.Empty;
    public string RaceName { get; set; } = string.Empty;
    public int Position { get; set; }
    public int TotalDrivers { get; set; }
    public int PointsEarned { get; set; }
    public int CreditsEarned { get; set; }
    public DateTime CompletedAtUtc { get; set; } = DateTime.UtcNow;
}

public class CareerRaceRecord
{
    public DateTime CompletedAtUtc { get; set; } = DateTime.UtcNow;
    public string? ChampionshipId { get; set; }
    public string? ChampionshipName { get; set; }
    public string? RaceId { get; set; }
    public string? RaceName { get; set; }
    public string CarId { get; set; } = string.Empty;
    public string CarName { get; set; } = string.Empty;
    public string TrackId { get; set; } = string.Empty;
    public string TrackConfigId { get; set; } = string.Empty;
    public int Laps { get; set; }
    public int AiCount { get; set; }
    public int AiLevel { get; set; }
    public int Position { get; set; }
    public int TotalDrivers { get; set; }
    public int LapsCompleted { get; set; }
    public int? BestLapMs { get; set; }
    public int? TotalTimeMs { get; set; }
    public int CreditsEarned { get; set; }
    public bool FastestLap { get; set; }
}

public record RewardBreakdown(
    int BasePurse,
    int PositionCredits,
    int FastestLapBonus,
    int TotalCredits,
    bool HasCompletedLap,
    bool AchievedFastestLap,
    string Summary);
