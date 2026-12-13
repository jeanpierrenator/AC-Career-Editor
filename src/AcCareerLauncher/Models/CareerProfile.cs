namespace AcCareerLauncher.Models;

/// <summary>
/// Persistent player career state stored in %AppData%/AcCareerLauncher/career.json.
/// </summary>
public class CareerProfile
{
    public const int DefaultStartingCredits = 30_000;

    public string DriverName { get; set; } = "Player";
    public int Credits { get; set; } = DefaultStartingCredits;
    public int RacesCompleted { get; set; }
    public int Wins { get; set; }
    public int Podiums { get; set; }
    public int TotalEarnings { get; set; }
    public List<OwnedCar> OwnedCars { get; set; } = new();
    public List<CareerRaceRecord> RaceHistory { get; set; } = new();
}

public class OwnedCar
{
    public required string CarId { get; set; }
    public string PreferredSkinId { get; set; } = string.Empty;
    public int PurchasePrice { get; set; }
    public DateTime PurchasedAtUtc { get; set; } = DateTime.UtcNow;
    public int Races { get; set; }
    public int Wins { get; set; }
    public int? BestFinish { get; set; }
}

public class CareerRaceRecord
{
    public DateTime CompletedAtUtc { get; set; } = DateTime.UtcNow;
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
