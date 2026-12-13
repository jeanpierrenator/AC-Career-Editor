using System.IO;
using System.Text.Json;
using AcCareerLauncher.Models;

namespace AcCareerLauncher.Services;

/// <summary>
/// Manages persistent career state (credits, owned cars, race history) in %AppData%/AcCareerLauncher/career.json.
/// </summary>
public class CareerService
{
    private const int MaxHistoryEntries = 100;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly RewardCalculator _rewardCalculator = new();

    public CareerProfile Profile { get; private set; }

    public CareerService()
    {
        Profile = LoadFromDisk();
    }

    private static string CareerPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "AcCareerLauncher",
        "career.json");

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(CareerPath)!);
        File.WriteAllText(CareerPath, JsonSerializer.Serialize(Profile, JsonOptions));
    }

    public void Reset()
    {
        var preservedName = string.IsNullOrWhiteSpace(Profile.DriverName) ? "Player" : Profile.DriverName;
        Profile = new CareerProfile { DriverName = preservedName };
        Save();
    }

    public void UpdateDriverName(string driverName)
    {
        var cleaned = string.IsNullOrWhiteSpace(driverName) ? "Player" : driverName.Trim();
        if (string.Equals(Profile.DriverName, cleaned, StringComparison.Ordinal))
        {
            return;
        }

        Profile.DriverName = cleaned;
        Save();
    }

    /// <summary>
    /// Ensures a brand-new career with no owned cars has enough starting credits to buy at least the cheapest installed car.
    /// </summary>
    public bool EnsureStarterBudget(int cheapestCarPrice)
    {
        if (cheapestCarPrice <= 0 || Profile.OwnedCars.Count > 0 || Profile.RacesCompleted > 0)
        {
            return false;
        }

        if (Profile.Credits >= cheapestCarPrice)
        {
            return false;
        }

        Profile.Credits = cheapestCarPrice;
        Save();
        return true;
    }

    public bool OwnsCar(string carId)
    {
        return Profile.OwnedCars.Any(c => string.Equals(c.CarId, carId, StringComparison.OrdinalIgnoreCase));
    }

    public OwnedCar? GetOwnedCar(string carId)
    {
        return Profile.OwnedCars.FirstOrDefault(c => string.Equals(c.CarId, carId, StringComparison.OrdinalIgnoreCase));
    }

    public bool TryBuyCar(CarInfo car, out string error)
    {
        if (OwnsCar(car.CarId))
        {
            error = $"You already own {car.DisplayName}.";
            return false;
        }

        if (Profile.Credits < car.Price)
        {
            error = $"Not enough credits to buy {car.DisplayName} (need {car.Price:N0} Cr, have {Profile.Credits:N0} Cr).";
            return false;
        }

        Profile.Credits -= car.Price;
        Profile.OwnedCars.Add(new OwnedCar
        {
            CarId = car.CarId,
            PreferredSkinId = car.AvailableSkins.FirstOrDefault() ?? string.Empty,
            PurchasePrice = car.Price,
            PurchasedAtUtc = DateTime.UtcNow
        });

        Save();
        error = string.Empty;
        return true;
    }

    public int GetSellValue(OwnedCar owned, int catalogPrice)
    {
        var baseValue = owned.PurchasePrice > 0 ? owned.PurchasePrice : catalogPrice;
        return Math.Max(500, (int)(Math.Round((baseValue * 0.60) / 50.0) * 50));
    }

    public bool TrySellCar(string carId, int catalogPrice, out int refund, out string error)
    {
        var owned = GetOwnedCar(carId);
        if (owned is null)
        {
            refund = 0;
            error = "Car is not in your garage.";
            return false;
        }

        refund = GetSellValue(owned, catalogPrice);
        Profile.OwnedCars.Remove(owned);
        Profile.Credits += refund;
        Save();

        error = string.Empty;
        return true;
    }

    public void SetPreferredSkin(string carId, string skinId)
    {
        var owned = GetOwnedCar(carId);
        if (owned is null || string.Equals(owned.PreferredSkinId, skinId, StringComparison.Ordinal))
        {
            return;
        }

        owned.PreferredSkinId = skinId;
        Save();
    }

    public (RewardBreakdown Breakdown, CareerRaceRecord? Record) RecordRaceResult(
        TestRaceConfig config,
        string carDisplayName,
        RaceResult result)
    {
        var breakdown = _rewardCalculator.Calculate(config, result);
        var player = result.PlayerResult;

        if (!breakdown.HasCompletedLap || player is null)
        {
            return (breakdown, null);
        }

        Profile.Credits += breakdown.TotalCredits;
        Profile.TotalEarnings += breakdown.TotalCredits;
        Profile.RacesCompleted++;

        var isCompetitiveRace = config.AiCount > 0 && result.Standings.Count > 1;
        if (isCompetitiveRace && player.Position == 1)
        {
            Profile.Wins++;
        }

        if (isCompetitiveRace && player.Position <= 3)
        {
            Profile.Podiums++;
        }

        var owned = GetOwnedCar(config.CarId);
        if (owned is not null)
        {
            owned.Races++;
            if (isCompetitiveRace && player.Position == 1)
            {
                owned.Wins++;
            }

            if (owned.BestFinish is null || player.Position < owned.BestFinish.Value)
            {
                owned.BestFinish = player.Position;
            }
        }

        var record = new CareerRaceRecord
        {
            CompletedAtUtc = DateTime.UtcNow,
            CarId = config.CarId,
            CarName = carDisplayName,
            TrackId = config.TrackId,
            TrackConfigId = config.TrackConfigId,
            Laps = config.Laps,
            AiCount = config.AiCount,
            AiLevel = config.AiLevel,
            Position = player.Position,
            TotalDrivers = result.Standings.Count,
            LapsCompleted = player.LapsCompleted,
            BestLapMs = player.BestLapMs,
            TotalTimeMs = player.TotalTimeMs,
            CreditsEarned = breakdown.TotalCredits,
            FastestLap = breakdown.AchievedFastestLap
        };

        Profile.RaceHistory.Insert(0, record);
        if (Profile.RaceHistory.Count > MaxHistoryEntries)
        {
            Profile.RaceHistory.RemoveRange(MaxHistoryEntries, Profile.RaceHistory.Count - MaxHistoryEntries);
        }

        Save();
        return (breakdown, record);
    }

    private static CareerProfile LoadFromDisk()
    {
        try
        {
            if (File.Exists(CareerPath))
            {
                var loaded = JsonSerializer.Deserialize<CareerProfile>(File.ReadAllText(CareerPath));
                if (loaded is not null)
                {
                    loaded.OwnedCars ??= new List<OwnedCar>();
                    loaded.RaceHistory ??= new List<CareerRaceRecord>();
                    if (string.IsNullOrWhiteSpace(loaded.DriverName))
                    {
                        loaded.DriverName = "Player";
                    }

                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to a fresh career profile when career.json is missing or corrupted.
        }

        return new CareerProfile();
    }
}
