using AcCareerCore.Models;
using AcCareerCore.Services;

namespace AcCareerLauncher.Services;

public sealed record GraphicalStateSnapshot(
    string AcRoot,
    bool HasValidAcRoot,
    LoadedCareerPackage? Package,
    CareerProfile Profile,
    IReadOnlyList<CarInfo> Catalog,
    IReadOnlyDictionary<string, CarInfo> CatalogById,
    IReadOnlyDictionary<string, TrackInfo> TracksByKey,
    IReadOnlySet<string> InstalledTrackKeys,
    IReadOnlyList<string> Weathers,
    string DefaultWeatherId,
    ImageLoaderService ImageLoader,
    CareerService CareerService,
    RaceEligibilityService EligibilityService,
    RewardCalculator RewardCalculator);

public interface IGraphicalCareerHost
{
    void SwitchToDebugMode();
    void BrowseAcFolder();
    void BrowseCareerPack();
    void ReloadCareerPack();
    void UnloadCareerPack();
    void ResetCareer();
    void UpdateDriverName(string name);
    bool BuyCar(string carId, bool buyAftermarket);
    bool SellCar(string carId);
    void SetPreferredSkin(string carId, string skinId);
    void AbandonChampionship(string championshipId);
    Task LaunchChampionshipRaceAsync(ChampionshipDefinition championship, string carId, string skinId);
    Task LaunchStandaloneRaceAsync(
        string carId,
        string skinId,
        string trackId,
        string trackConfigId,
        string weatherId,
        int laps,
        int aiCount,
        int aiLevel,
        int startPositionMode);
}
