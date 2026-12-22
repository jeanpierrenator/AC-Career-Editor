using System.IO;
using System.Text.Json;
using AcCareerCore.Models;
using AcCareerCore.Services;
using AcCareerLauncher.Models;

namespace AcCareerLauncher.Services;

/// <summary>
/// Manages persistent career state in either:
/// - Career Pack mode: &lt;careerFolder&gt;/save.json (using CareerPackageService.JsonOptions)
/// - Standalone mode: %AppData%/AcCareerLauncher/career.json
/// </summary>
public class CareerService
{
    private const int MaxHistoryEntries = 100;

    private readonly RewardCalculator _rewardCalculator = new();
    private readonly Random _random = new();

    public CareerProfile Profile { get; private set; }
    public LoadedCareerPackage? ActivePackage { get; private set; }
    public bool HasActivePackage => ActivePackage is not null;

    public CareerService()
    {
        Profile = LoadFromDisk(StandaloneCareerPath);
    }

    private static string StandaloneCareerPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "AcCareerLauncher",
        "career.json");

    private string CurrentSavePath => ActivePackage?.SavePath ?? StandaloneCareerPath;

    public void LoadPackage(LoadedCareerPackage package, IReadOnlyDictionary<string, CarInfo> installedCarsById)
    {
        ActivePackage = package;
        var saveExists = File.Exists(package.SavePath);
        if (saveExists)
        {
            Profile = LoadFromDisk(package.SavePath);
            if (string.IsNullOrWhiteSpace(Profile.CareerId))
            {
                Profile.CareerId = package.Manifest.Id;
            }
        }
        else
        {
            Profile = CreateFreshPackageProfile(package, "Player", installedCarsById);
            Save();
        }
    }

    public void UnloadPackage()
    {
        ActivePackage = null;
        Profile = LoadFromDisk(StandaloneCareerPath);
    }

    public void Save()
    {
        var path = CurrentSavePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(Profile, CareerPackageService.JsonOptions));
    }

    public void Reset(IReadOnlyDictionary<string, CarInfo>? installedCarsById = null)
    {
        var preservedName = string.IsNullOrWhiteSpace(Profile.DriverName) ? "Player" : Profile.DriverName;
        if (ActivePackage is not null)
        {
            Profile = CreateFreshPackageProfile(ActivePackage, preservedName, installedCarsById);
        }
        else
        {
            Profile = new CareerProfile { DriverName = preservedName };
        }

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
    /// Ensures a brand-new standalone career with no owned cars has enough starting credits
    /// to buy at least the cheapest installed car. Skipped when a career pack is active.
    /// </summary>
    public bool EnsureStarterBudget(int cheapestCarPrice)
    {
        if (ActivePackage is not null || cheapestCarPrice <= 0 || Profile.OwnedCars.Count > 0 || Profile.RacesCompleted > 0)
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
            AcquiredFrom = "Dealership",
            PurchasedAtUtc = DateTime.UtcNow
        });

        Save();
        error = string.Empty;
        return true;
    }

    public bool TryBuyCareerCar(CareerCarEntry entry, CarInfo? installedInfo, bool buyAftermarket, out int pricePaid, out string error)
    {
        pricePaid = 0;
        var displayName = string.IsNullOrWhiteSpace(entry.DisplayName)
            ? (installedInfo?.DisplayName ?? entry.CarId)
            : entry.DisplayName;

        if (OwnsCar(entry.CarId))
        {
            error = $"You already own {displayName}.";
            return false;
        }

        if (installedInfo is null)
        {
            error = $"{displayName} ({entry.CarId}) is not installed in your Assetto Corsa folder.";
            return false;
        }

        if (buyAftermarket && !entry.CanBuyAftermarket)
        {
            error = $"{displayName} is not available in the aftermarket.";
            return false;
        }

        if (!buyAftermarket && !entry.CanBuyNew)
        {
            error = $"{displayName} is not available in the new dealership.";
            return false;
        }

        pricePaid = buyAftermarket ? entry.EffectiveAftermarketPrice : entry.Price;
        if (Profile.Credits < pricePaid)
        {
            error = $"Not enough credits to buy {displayName} (need {pricePaid:N0} Cr, have {Profile.Credits:N0} Cr).";
            return false;
        }

        Profile.Credits -= pricePaid;
        Profile.OwnedCars.Add(new OwnedCar
        {
            CarId = entry.CarId,
            PreferredSkinId = installedInfo.AvailableSkins.FirstOrDefault() ?? string.Empty,
            PurchasePrice = pricePaid,
            AcquiredFrom = buyAftermarket ? "Aftermarket" : "Dealership",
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

    public bool TrySpendCredits(int amount, out string error)
    {
        if (amount < 0)
        {
            error = "Credit amount cannot be negative.";
            return false;
        }

        if (Profile.Credits < amount)
        {
            error = $"Not enough credits (need {amount:N0} Cr, have {Profile.Credits:N0} Cr).";
            return false;
        }

        Profile.Credits -= amount;
        Save();
        error = string.Empty;
        return true;
    }

    /// <summary>
    /// Applies a tuning configuration to an owned car: charges the cost delta over current tuning,
    /// builds/updates the clone folder via TuningService, and persists OwnedCar.Tuning.
    /// On failure nothing is charged and no state is changed.
    /// </summary>
    public bool TryApplyTuning(string acRoot, string carId, TunedCarState desired, string? displayName, out int cost, out string error)
    {
        cost = 0;
        var owned = GetOwnedCar(carId);
        if (owned is null)
        {
            error = "Car is not in your garage.";
            return false;
        }

        var currentCost = TuningPricing.TotalCost(owned.PurchasePrice, owned.Tuning);
        var desiredCost = TuningPricing.TotalCost(owned.PurchasePrice, desired);
        cost = Math.Max(0, desiredCost - currentCost);

        if (Profile.Credits < cost)
        {
            error = $"Not enough credits for tuning (need {cost:N0} Cr, have {Profile.Credits:N0} Cr).";
            return false;
        }

        var tuningService = new TuningService();
        desired.BaseCarId = carId;
        var applyResult = tuningService.Apply(acRoot, carId, desired, displayName);
        if (!applyResult.Success)
        {
            error = applyResult.Error ?? "Tuning apply failed.";
            return false;
        }

        // Remove the previous clone if the new configuration moved to a different folder.
        if (owned.Tuning is not null
            && !string.Equals(owned.Tuning.CloneCarId, desired.CloneCarId, StringComparison.OrdinalIgnoreCase))
        {
            tuningService.ResetToStock(acRoot, owned.Tuning.CloneCarId);
        }

        Profile.Credits -= cost;
        owned.Tuning = desired;
        Save();

        error = string.Empty;
        return true;
    }

    public void ResetTuning(string acRoot, string carId)
    {
        var owned = GetOwnedCar(carId);
        if (owned?.Tuning is null)
        {
            return;
        }

        new TuningService().ResetToStock(acRoot, owned.Tuning.CloneCarId);
        owned.Tuning = null;
        Save();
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

    public ChampionshipProgress GetOrCreateChampionshipProgress(string championshipId)
    {
        if (!Profile.ChampionshipProgress.TryGetValue(championshipId, out var progress))
        {
            progress = new ChampionshipProgress { ChampionshipId = championshipId };
            Profile.ChampionshipProgress[championshipId] = progress;
        }

        return progress;
    }

    public ActiveChampionshipRun StartOrResumeChampionship(ChampionshipDefinition championship, string carId)
    {
        var progress = GetOrCreateChampionshipProgress(championship.Id);
        if (progress.ActiveRun is null)
        {
            progress.Attempts++;
            progress.ActiveRun = new ActiveChampionshipRun
            {
                CarId = carId,
                NextRaceIndex = 0
            };
            Save();
        }

        return progress.ActiveRun;
    }

    public void AbandonChampionship(string championshipId)
    {
        if (Profile.ChampionshipProgress.TryGetValue(championshipId, out var progress) && progress.ActiveRun is not null)
        {
            progress.ActiveRun = null;
            Save();
        }
    }

    public RaceOutcome RecordRaceResult(
        TestRaceConfig config,
        string carDisplayName,
        RaceResult result,
        ChampionshipDefinition? championship = null,
        ChampionshipRace? championshipRace = null,
        IReadOnlyDictionary<string, CarInfo>? installedCarsById = null)
    {
        var player = result.PlayerResult;
        var achievedFastestLap = DidPlayerAchieveFastestLap(result);
        var lapsCompleted = player?.LapsCompleted ?? 0;

        var breakdown = championshipRace is not null
            ? _rewardCalculator.CalculateFromPayouts(
                championshipRace.Payouts,
                player?.Position ?? result.Standings.Count,
                result.Standings.Count,
                lapsCompleted,
                achievedFastestLap)
            : _rewardCalculator.CalculateDynamic(
                config.Laps,
                config.AiCount,
                config.AiLevel,
                player?.Position ?? result.Standings.Count,
                result.Standings.Count,
                lapsCompleted,
                achievedFastestLap);

        if (!breakdown.HasCompletedLap || player is null)
        {
            return new RaceOutcome(breakdown, null, null);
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

        var owned = GetOwnedCar(config.EffectiveCarId);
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
            ChampionshipId = championship?.Id,
            ChampionshipName = championship?.Name,
            RaceId = championshipRace?.Id,
            RaceName = championshipRace?.Name,
            CarId = config.EffectiveCarId,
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

        ChampionshipCompletionSummary? champSummary = null;
        if (championship is not null && championshipRace is not null)
        {
            champSummary = UpdateChampionshipProgress(championship, championshipRace, result, breakdown.TotalCredits, installedCarsById, config.EffectiveCarId);
        }

        Save();
        return new RaceOutcome(breakdown, record, champSummary);
    }

    private ChampionshipCompletionSummary? UpdateChampionshipProgress(
        ChampionshipDefinition championship,
        ChampionshipRace race,
        RaceResult result,
        int creditsEarned,
        IReadOnlyDictionary<string, CarInfo>? installedCarsById,
        string recordedCarId)
    {
        var player = result.PlayerResult;
        if (player is null)
        {
            return null;
        }

        var progress = GetOrCreateChampionshipProgress(championship.Id);
        // race_out.json reports the clone car id; career progress must track the base car.
        progress.ActiveRun ??= new ActiveChampionshipRun { CarId = recordedCarId, NextRaceIndex = 0 };
        var run = progress.ActiveRun;

        var pointsEarned = RewardCalculator.GetChampionshipPoints(player.Position);
        run.PlayerPoints += pointsEarned;

        foreach (var entry in result.Standings)
        {
            if (entry.IsPlayer)
            {
                continue;
            }

            var aiPts = RewardCalculator.GetChampionshipPoints(entry.Position);
            run.AiPoints.TryGetValue(entry.DriverName, out var existing);
            run.AiPoints[entry.DriverName] = existing + aiPts;
        }

        run.CompletedRaces.Add(new ChampionshipRaceStanding
        {
            RaceId = race.Id,
            RaceName = race.Name,
            Position = player.Position,
            TotalDrivers = result.Standings.Count,
            PointsEarned = pointsEarned,
            CreditsEarned = creditsEarned,
            CompletedAtUtc = DateTime.UtcNow
        });

        run.NextRaceIndex++;

        if (run.NextRaceIndex < championship.Races.Count)
        {
            return null;
        }

        var finalStanding = 1 + run.AiPoints.Values.Count(pts => pts > run.PlayerPoints);
        progress.Completions++;
        if (progress.BestStanding is null || finalStanding < progress.BestStanding.Value)
        {
            progress.BestStanding = finalStanding;
        }

        var prizeMoney = Math.Max(0, championship.PrizeMoney.GetForStanding(finalStanding));
        if (prizeMoney > 0)
        {
            Profile.Credits += prizeMoney;
            Profile.TotalEarnings += prizeMoney;
        }

        string? prizeCarId = null;
        if (championship.PrizeCar.Mode != PrizeCarMode.None
            && finalStanding <= championship.PrizeCar.MinPosition
            && championship.PrizeCar.CarIds.Count > 0)
        {
            prizeCarId = SelectPrizeCarId(championship.PrizeCar);
            if (!string.IsNullOrWhiteSpace(prizeCarId))
            {
                progress.PrizeCarAwarded = true;
                if (!progress.PrizeCarsWon.Contains(prizeCarId, StringComparer.OrdinalIgnoreCase))
                {
                    progress.PrizeCarsWon.Add(prizeCarId);
                }

                if (!OwnsCar(prizeCarId))
                {
                    CarInfo? info = null;
                    installedCarsById?.TryGetValue(prizeCarId, out info);
                    Profile.OwnedCars.Add(new OwnedCar
                    {
                        CarId = prizeCarId,
                        PreferredSkinId = info?.AvailableSkins.FirstOrDefault() ?? string.Empty,
                        PurchasePrice = 0,
                        AcquiredFrom = $"Prize: {championship.Name}",
                        PurchasedAtUtc = DateTime.UtcNow
                    });
                }
            }
        }

        var totalPoints = run.PlayerPoints;
        progress.ActiveRun = null;

        return new ChampionshipCompletionSummary(
            championship.Name,
            finalStanding,
            totalPoints,
            prizeMoney,
            prizeCarId);
    }

    private string? SelectPrizeCarId(PrizeCarConfig prizeCar)
    {
        if (prizeCar.CarIds.Count == 0)
        {
            return null;
        }

        if (prizeCar.Mode == PrizeCarMode.Single)
        {
            return prizeCar.CarIds[0];
        }

        var candidates = prizeCar.AllowDuplicate
            ? prizeCar.CarIds
            : prizeCar.CarIds.Where(id => !OwnsCar(id)).ToList();

        if (candidates.Count == 0)
        {
            candidates = prizeCar.CarIds;
        }

        return candidates[_random.Next(candidates.Count)];
    }

    private static bool DidPlayerAchieveFastestLap(RaceResult result)
    {
        var player = result.PlayerResult;
        if (player is null || player.LapsCompleted <= 0 || player.BestLapMs is null or <= 0)
        {
            return false;
        }

        var fastestOverall = result.Standings
            .Where(s => s.BestLapMs is > 0)
            .Select(s => s.BestLapMs!.Value)
            .DefaultIfEmpty(int.MaxValue)
            .Min();

        return player.BestLapMs.Value <= fastestOverall;
    }

    private static CareerProfile CreateFreshPackageProfile(
        LoadedCareerPackage package,
        string driverName,
        IReadOnlyDictionary<string, CarInfo>? installedCarsById)
    {
        var profile = new CareerProfile
        {
            CareerId = package.Manifest.Id,
            DriverName = driverName,
            Credits = Math.Max(0, package.Manifest.StartingCredits)
        };

        if (!string.IsNullOrWhiteSpace(package.Manifest.StarterCarId))
        {
            var starterId = package.Manifest.StarterCarId.Trim();
            CarInfo? info = null;
            installedCarsById?.TryGetValue(starterId, out info);
            profile.OwnedCars.Add(new OwnedCar
            {
                CarId = starterId,
                PreferredSkinId = info?.AvailableSkins.FirstOrDefault() ?? string.Empty,
                PurchasePrice = 0,
                AcquiredFrom = "Starter",
                PurchasedAtUtc = DateTime.UtcNow
            });
        }

        return profile;
    }

    private static CareerProfile LoadFromDisk(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<CareerProfile>(
                    File.ReadAllText(path),
                    CareerPackageService.JsonOptions);

                if (loaded is not null)
                {
                    loaded.OwnedCars ??= new List<OwnedCar>();
                    loaded.RaceHistory ??= new List<CareerRaceRecord>();
                    loaded.ChampionshipProgress ??= new Dictionary<string, ChampionshipProgress>(StringComparer.OrdinalIgnoreCase);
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
            // Fall back to a fresh career profile when save.json / career.json is missing or corrupted.
        }

        return new CareerProfile();
    }
}

public sealed record ChampionshipCompletionSummary(
    string ChampionshipName,
    int FinalStanding,
    int TotalPoints,
    int PrizeMoney,
    string? PrizeCarId);

public sealed record RaceOutcome(
    RewardBreakdown Breakdown,
    CareerRaceRecord? Record,
    ChampionshipCompletionSummary? ChampionshipCompletion);
