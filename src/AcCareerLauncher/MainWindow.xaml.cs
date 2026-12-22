using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AcCareerCore.Models;
using AcCareerCore.Services;
using AcCareerLauncher.Models;
using AcCareerLauncher.Services;
using Microsoft.Win32;

namespace AcCareerLauncher;

public partial class MainWindow : Window, IGraphicalCareerHost
{
    private const string DefaultLayoutLabel = "(default)";
    private const string StartPoleLabel = "P1 (Pole)";
    private const string StartMidLabel = "Mid-Grid";
    private const string StartBackLabel = "Back of Grid";

    private static readonly Brush EligibleBrush = new SolidColorBrush(Color.FromRgb(0x1B, 0x6E, 0x2D));
    private static readonly Brush IneligibleBrush = new SolidColorBrush(Color.FromRgb(0xB7, 0x1C, 0x1C));

    private readonly AcPathService _pathService = new();
    private readonly AcCatalogService _catalogService;
    private readonly CareerPackageService _packageService = new();
    private readonly RaceEligibilityService _eligibilityService = new();
    private readonly CareerService _careerService = new();
    private readonly RewardCalculator _rewardCalculator = new();
    private readonly RaceIniWriter _iniWriter = new();
    private readonly GameLauncher _launcher = new();
    private readonly RaceResultReader _resultReader = new();
    private readonly LogService _log = new();
    private readonly ImageLoaderService _imageLoader = new();
    private AppSettings _settings;
    private CancellationTokenSource? _monitorCts;

    private IReadOnlyList<CarInfo> _catalog = Array.Empty<CarInfo>();
    private Dictionary<string, CarInfo> _catalogById = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, TrackInfo> _tracksByKey = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _installedTrackKeys = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<string> _weathers = Array.Empty<string>();
    private string _defaultWeatherId = "3_clear";
    private bool _hasValidAcRoot;
    private bool _suppressUiEvents;

    public MainWindow()
    {
        _catalogService = new AcCatalogService(_pathService);

        InitializeComponent();
        GraphicalView.Initialize(this);
        _settings = AppSettings.Load();
        _log.Logged += message => Dispatcher.Invoke(() =>
        {
            LogList.Items.Add(message);
            LogList.ScrollIntoView(LogList.Items[^1]);
        });

        CareerStartPosCombo.Items.Add(StartPoleLabel);
        CareerStartPosCombo.Items.Add(StartMidLabel);
        CareerStartPosCombo.Items.Add(StartBackLabel);
        CareerStartPosCombo.SelectedIndex = 2;

        InitTuningCombos();

        if (!string.IsNullOrWhiteSpace(_settings.AcRootPath))
        {
            AcPathBox.Text = _settings.AcRootPath;
        }

        ValidateAcPath(log: false);

        if (!string.IsNullOrWhiteSpace(_settings.LastCareerPath)
            && File.Exists(Path.Combine(_settings.LastCareerPath, "career.json")))
        {
            TryLoadCareerPackage(_settings.LastCareerPath, log: false);
        }

        RefreshAllCareerViews();
        UpdateEstimatedPurse();
    }

    protected override void OnClosed(EventArgs e)
    {
        _monitorCts?.Cancel();
        _monitorCts?.Dispose();
        base.OnClosed(e);
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select the Assetto Corsa installation folder"
        };

        if (Directory.Exists(AcPathBox.Text))
        {
            dialog.InitialDirectory = AcPathBox.Text;
        }

        if (dialog.ShowDialog(this) == true)
        {
            AcPathBox.Text = dialog.FolderName;
            ValidateAcPath(log: true);
        }
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        ValidateAcPath(log: true);
    }

    private void BrowseCareerButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select a Career Pack folder (containing career.json)"
        };

        if (!string.IsNullOrWhiteSpace(_settings.LastCareerPath) && Directory.Exists(_settings.LastCareerPath))
        {
            dialog.InitialDirectory = _settings.LastCareerPath;
        }

        if (dialog.ShowDialog(this) == true)
        {
            TryLoadCareerPackage(dialog.FolderName, log: true);
        }
    }

    private void ReloadCareerButton_Click(object sender, RoutedEventArgs e)
    {
        if (_careerService.ActivePackage is not null)
        {
            TryLoadCareerPackage(_careerService.ActivePackage.FolderPath, log: true);
        }
    }

    private void UnloadCareerButton_Click(object sender, RoutedEventArgs e)
    {
        _careerService.UnloadPackage();
        _settings.LastCareerPath = null;
        _settings.Save();
        UpdateCareerPackHeader();
        RefreshAllCareerViews();
        _log.Info("Switched to Standalone Career mode.");
    }

    private void TryLoadCareerPackage(string folderPath, bool log)
    {
        try
        {
            var package = _packageService.Load(folderPath);
            _careerService.LoadPackage(package, _catalogById);
            _settings.LastCareerPath = folderPath;
            _settings.Save();

            UpdateCareerPackHeader();
            RefreshAllCareerViews();

            if (log)
            {
                _log.Info($"Loaded career pack '{package.Manifest.Name}' ({package.Championships.Count} championship(s), {package.CarList.Cars.Count} car(s)).");
            }

            if (_catalogById.Count > 0)
            {
                var installedCarIds = new HashSet<string>(_catalogById.Keys, StringComparer.OrdinalIgnoreCase);
                var issues = CareerPackageService.Validate(package, installedCarIds, _installedTrackKeys);
                foreach (var issue in issues)
                {
                    _log.Error($"[Pack] {issue}");
                }
            }
        }
        catch (Exception ex)
        {
            _log.Error($"Failed to load career pack '{folderPath}': {ex.Message}");
        }
    }

    private void UpdateCareerPackHeader()
    {
        if (_careerService.ActivePackage is { } pkg)
        {
            CareerPackStatusText.Text = $"{pkg.Manifest.Name} — {pkg.Championships.Count} championship(s), {pkg.CarList.Cars.Count} car(s) ({pkg.FolderPath})";
            ReloadCareerButton.IsEnabled = true;
            UnloadCareerButton.IsEnabled = true;
        }
        else
        {
            CareerPackStatusText.Text = "Standalone Mode (no career pack loaded)";
            ReloadCareerButton.IsEnabled = false;
            UnloadCareerButton.IsEnabled = false;
        }
    }

    private void DriverNameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        _careerService.UpdateDriverName(DriverNameBox.Text);
        RefreshCareerStatus();
    }

    private void ResetCareerButton_Click(object sender, RoutedEventArgs e)
    {
        var scopeText = _careerService.HasActivePackage
            ? $"Reset '{_careerService.ActivePackage!.Manifest.Name}' progress, credits, and garage back to starting defaults?"
            : "Reset your career credits, garage, and race history back to starting defaults?";

        var confirm = MessageBox.Show(
            this,
            scopeText,
            "Reset Career",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        _careerService.Reset(_catalogById);
        if (!_careerService.HasActivePackage && _catalog.Count > 0)
        {
            _careerService.EnsureStarterBudget(_catalog.Min(c => c.Price));
        }

        RefreshAllCareerViews();
        _log.Info("Career profile reset to starting state.");
    }

    private void GoToDealershipButton_Click(object sender, RoutedEventArgs e)
    {
        MainTabs.SelectedItem = DealershipTab;
    }

    private void TrackCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        LoadTrackConfigs(TrackCombo.SelectedItem as string, ConfigCombo);
    }

    private void CareerTrackCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        LoadTrackConfigs(CareerTrackCombo.SelectedItem as string, CareerConfigCombo);
    }

    private void CareerCarCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents)
        {
            return;
        }

        LoadSkinsForCarCombo(CareerCarCombo, CareerSkinCombo);
        UpdateCareerLaunchEnabled();
    }

    private void CareerSkinCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents)
        {
            return;
        }

        if (CareerCarCombo.SelectedItem is GarageCarItem item && CareerSkinCombo.SelectedItem is string skinId)
        {
            _careerService.SetPreferredSkin(item.CarId, skinId);
            RefreshGarageGrid(item.CarId);
        }
    }

    private void ChampCarCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents)
        {
            return;
        }

        LoadSkinsForCarCombo(ChampCarCombo, ChampSkinCombo);
        UpdateChampionshipEligibilityAndLaunch();
    }

    private void ChampSkinCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents)
        {
            return;
        }

        if (ChampCarCombo.SelectedItem is GarageCarItem item && ChampSkinCombo.SelectedItem is string skinId)
        {
            _careerService.SetPreferredSkin(item.CarId, skinId);
            RefreshGarageGrid(item.CarId);
        }
    }

    private void ChampionshipsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents)
        {
            return;
        }

        RefreshSelectedChampionshipDetails();
    }

    private void ChampAbandonButton_Click(object sender, RoutedEventArgs e)
    {
        if (ChampionshipsList.SelectedItem is not ChampionshipListItem item)
        {
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"Abandon your current run in '{item.Name}'? Your race points in this run will be lost.",
            "Abandon Championship",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        _careerService.AbandonChampionship(item.Entry.Definition.Id);
        _log.Info($"Abandoned championship '{item.Name}'.");
        RefreshChampionshipsList(item.Entry.Definition.Id);
        RefreshSelectedChampionshipDetails();
    }

    private void CareerPrizeInputs_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateEstimatedPurse();
    }

    private void GarageGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var hasSelection = GarageGrid.SelectedItem is GarageCarItem;
        SelectGarageCarButton.IsEnabled = hasSelection;
        SellCarButton.IsEnabled = hasSelection;
        RefreshTuningPanel();
    }

    private static readonly string[] EngineStageLabels = { "Stock", "Stage 1", "Stage 2", "Stage 3" };
    private static readonly string[] TurboLabels = { "None", "Street", "Sport", "Race" };
    private static readonly string[] GearboxLabels = { "Stock", "Close-Ratio", "Fully Customizable" };
    private static readonly string[] WeightLabels = { "Stock", "-5%", "-10%", "-16%" };
    private static readonly string[] TireLabels = { "Stock", "Street", "Semi-Slick", "Slick" };

    private void InitTuningCombos()
    {
        _suppressUiEvents = true;
        try
        {
            foreach (var combo in new[] { TuneEngineCombo, TuneTurboCombo, TuneGearboxCombo, TuneWeightCombo, TuneTiresCombo })
            {
                combo.Items.Clear();
            }

            foreach (var label in EngineStageLabels) TuneEngineCombo.Items.Add(label);
            foreach (var label in TurboLabels) TuneTurboCombo.Items.Add(label);
            foreach (var label in GearboxLabels) TuneGearboxCombo.Items.Add(label);
            foreach (var label in WeightLabels) TuneWeightCombo.Items.Add(label);
            foreach (var label in TireLabels) TuneTiresCombo.Items.Add(label);

            TuneEngineCombo.SelectedIndex = 0;
            TuneTurboCombo.SelectedIndex = 0;
            TuneGearboxCombo.SelectedIndex = 0;
            TuneWeightCombo.SelectedIndex = 0;
            TuneTiresCombo.SelectedIndex = 0;
        }
        finally
        {
            _suppressUiEvents = false;
        }
    }

    private void RefreshTuningPanel()
    {
        var selected = GarageGrid.SelectedItem as GarageCarItem;
        ApplyTuningButton.IsEnabled = selected is not null && _hasValidAcRoot;
        ResetTuningButton.IsEnabled = selected?.Tuning is { CloneCarId.Length: > 0 };

        _suppressUiEvents = true;
        try
        {
            var tuning = selected?.Tuning;
            TuneEngineCombo.SelectedIndex = Math.Clamp(tuning?.EngineStage ?? 0, 0, TuningPricing.MaxEngineStage);
            TuneTurboCombo.SelectedIndex = Math.Clamp((int)(tuning?.Turbo ?? TurboLevel.None), 0, TurboLabels.Length - 1);
            TuneGearboxCombo.SelectedIndex = Math.Clamp((int)(tuning?.Gearbox ?? GearboxType.Stock), 0, GearboxLabels.Length - 1);
            TuneWeightCombo.SelectedIndex = Math.Clamp(tuning?.WeightReductionStage ?? 0, 0, TuningPricing.MaxWeightReductionStage);
            TuneTiresCombo.SelectedIndex = Math.Clamp((int)(tuning?.Tires ?? TireCompoundLevel.Stock), 0, TireLabels.Length - 1);
        }
        finally
        {
            _suppressUiEvents = false;
        }

        UpdateTuningCostText();
    }

    private void TuningInputs_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_suppressUiEvents)
        {
            UpdateTuningCostText();
        }
    }

    private void UpdateTuningCostText()
    {
        if (GarageGrid.SelectedItem is not GarageCarItem selected)
        {
            return;
        }

        var desired = BuildDesiredTuning(selected.CarId);
        var delta = Math.Max(0,
            TuningPricing.TotalCost(selected.CatalogPrice, desired)
            - TuningPricing.TotalCost(selected.CatalogPrice, selected.Tuning));

        TuningCostText.Text = delta == 0
            ? "No changes to apply."
            : $"Upgrade cost: {delta:N0} Cr (Balance: {_careerService.Profile.Credits:N0} Cr)";
    }

    private TunedCarState BuildDesiredTuning(string baseCarId) => new()
    {
        BaseCarId = baseCarId,
        CloneCarId = _careerService.GetOwnedCar(baseCarId)?.Tuning?.CloneCarId ?? string.Empty,
        EngineStage = Math.Clamp(TuneEngineCombo.SelectedIndex, 0, TuningPricing.MaxEngineStage),
        Turbo = (TurboLevel)Math.Clamp(TuneTurboCombo.SelectedIndex, 0, TurboLabels.Length - 1),
        Gearbox = (GearboxType)Math.Clamp(TuneGearboxCombo.SelectedIndex, 0, GearboxLabels.Length - 1),
        WeightReductionStage = Math.Clamp(TuneWeightCombo.SelectedIndex, 0, TuningPricing.MaxWeightReductionStage),
        Tires = (TireCompoundLevel)Math.Clamp(TuneTiresCombo.SelectedIndex, 0, TireLabels.Length - 1)
    };

    private void ApplyTuningButton_Click(object sender, RoutedEventArgs e)
    {
        if (GarageGrid.SelectedItem is not GarageCarItem selected)
        {
            return;
        }

        var acRoot = AcPathBox.Text.Trim();
        var desired = BuildDesiredTuning(selected.CarId);
        var ok = _careerService.TryApplyTuning(acRoot, selected.CarId, desired, selected.DisplayName, out var cost, out var error);
        if (!ok)
        {
            _log.Error($"Tuning failed: {error}");
            return;
        }

        _log.Info(cost == 0
            ? $"Tuning applied to {selected.DisplayName} (no charge)."
            : $"Tuning applied to {selected.DisplayName} for {cost:N0} Cr.");

        RefreshAllCareerViews(selectCarId: selected.CarId);
    }

    private void ResetTuningButton_Click(object sender, RoutedEventArgs e)
    {
        if (GarageGrid.SelectedItem is not GarageCarItem selected)
        {
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"Reset {selected.DisplayName} to stock? Tuning upgrades will be removed (no refund).",
            "Reset Tuning",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        _careerService.ResetTuning(AcPathBox.Text.Trim(), selected.CarId);
        _log.Info($"Tuning reset to stock for {selected.DisplayName}.");
        RefreshAllCareerViews(selectCarId: selected.CarId);
    }

    /// <summary>
    /// Returns the tuned clone folder id when the car has applied tuning whose clone still exists,
    /// otherwise falls back to the stock car id (logged as an error).
    /// </summary>
    private string ResolveRaceCarId(string baseCarId)
    {
        var tuning = _careerService.GetOwnedCar(baseCarId)?.Tuning;
        if (tuning is null || string.IsNullOrWhiteSpace(tuning.CloneCarId))
        {
            return baseCarId;
        }

        var cloneDir = Path.Combine(AcPathBox.Text.Trim(), "content", "cars", tuning.CloneCarId);
        if (Directory.Exists(cloneDir))
        {
            return tuning.CloneCarId;
        }

        _log.Error($"Tuned clone '{tuning.CloneCarId}' is missing; launching with the stock car instead.");
        return baseCarId;
    }

    private void SelectGarageCarButton_Click(object sender, RoutedEventArgs e)
    {
        if (GarageGrid.SelectedItem is not GarageCarItem selected)
        {
            return;
        }

        var targetCombo = _careerService.HasActivePackage ? ChampCarCombo : CareerCarCombo;
        if (targetCombo.IsEnabled)
        {
            foreach (var item in targetCombo.Items.OfType<GarageCarItem>())
            {
                if (string.Equals(item.CarId, selected.CarId, StringComparison.OrdinalIgnoreCase))
                {
                    targetCombo.SelectedItem = item;
                    break;
                }
            }
        }

        MainTabs.SelectedItem = CareerRaceTab;
    }

    private void SellCarButton_Click(object sender, RoutedEventArgs e)
    {
        if (GarageGrid.SelectedItem is not GarageCarItem selected)
        {
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"Sell {selected.DisplayName} for {selected.SellValueDisplay}?",
            "Sell Car",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        var catalogPrice = GetCatalogPriceForCar(selected.CarId);
        if (_careerService.TrySellCar(selected.CarId, catalogPrice, out var refund, out var error))
        {
            _log.Info($"Sold {selected.DisplayName} for +{refund:N0} Cr. Balance: {_careerService.Profile.Credits:N0} Cr.");
            RefreshAllCareerViews();
        }
        else
        {
            _log.Error(error);
        }
    }

    private void DealershipSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        RefreshDealershipGrid();
    }

    private void DealershipGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateDealershipSelectionUi();
    }

    private void BuyCarButton_Click(object sender, RoutedEventArgs e)
    {
        if (DealershipGrid.SelectedItem is not DealershipRow selected)
        {
            return;
        }

        if (_careerService.HasActivePackage && selected.CareerEntry is not null)
        {
            if (_careerService.TryBuyCareerCar(selected.CareerEntry, selected.InstalledCar, buyAftermarket: false, out var paid, out var error))
            {
                _log.Info($"Purchased {selected.DisplayName} (New) for {paid:N0} Cr. Balance: {_careerService.Profile.Credits:N0} Cr.");
                RefreshAllCareerViews(selectCarId: selected.CarId);
            }
            else
            {
                _log.Error(error);
            }

            return;
        }

        if (selected.InstalledCar is not null)
        {
            if (_careerService.TryBuyCar(selected.InstalledCar, out var error))
            {
                _log.Info($"Purchased {selected.DisplayName} for {selected.InstalledCar.Price:N0} Cr. Balance: {_careerService.Profile.Credits:N0} Cr.");
                RefreshAllCareerViews(selectCarId: selected.CarId);
            }
            else
            {
                _log.Error(error);
            }
        }
    }

    private void BuyAftermarketButton_Click(object sender, RoutedEventArgs e)
    {
        if (DealershipGrid.SelectedItem is not DealershipRow selected || selected.CareerEntry is null)
        {
            return;
        }

        if (_careerService.TryBuyCareerCar(selected.CareerEntry, selected.InstalledCar, buyAftermarket: true, out var paid, out var error))
        {
            _log.Info($"Purchased {selected.DisplayName} (Aftermarket) for {paid:N0} Cr. Balance: {_careerService.Profile.Credits:N0} Cr.");
            RefreshAllCareerViews(selectCarId: selected.CarId);
        }
        else
        {
            _log.Error(error);
        }
    }

    private void ValidateAcPath(bool log)
    {
        var path = AcPathBox.Text.Trim();

        if (_pathService.IsAcRoot(path))
        {
            _hasValidAcRoot = true;
            _settings.AcRootPath = path;
            _settings.Save();

            PopulateContent(path);
            LaunchButton.IsEnabled = CarCombo.Items.Count > 0 && TrackCombo.Items.Count > 0;

            if (log)
            {
                _log.Info($"AC root accepted: {path}");
                _log.Info($"Found {_catalog.Count} car(s), {TrackCombo.Items.Count} track(s).");
            }
        }
        else
        {
            _hasValidAcRoot = false;
            _catalog = Array.Empty<CarInfo>();
            _catalogById.Clear();
            _tracksByKey.Clear();
            _installedTrackKeys.Clear();
            _weathers = Array.Empty<string>();
            CarCombo.Items.Clear();
            TrackCombo.Items.Clear();
            ConfigCombo.Items.Clear();
            CareerTrackCombo.Items.Clear();
            CareerConfigCombo.Items.Clear();
            CareerWeatherCombo.Items.Clear();
            LaunchButton.IsEnabled = false;
            RefreshAllCareerViews();

            if (log)
            {
                _log.Error($"Not a valid Assetto Corsa folder (expected content/cars, apps and acs.exe): '{path}'");
            }
        }
    }

    private void PopulateContent(string acRoot)
    {
        // Tuning clones live in content/cars but must never appear as buyable/drivable catalog entries.
        _catalog = _catalogService.LoadCarCatalog(acRoot)
            .Where(c => !TuningService.IsTuningCloneId(c.CarId))
            .ToList();
        _catalogById = _catalog.ToDictionary(c => c.CarId, StringComparer.OrdinalIgnoreCase);
        var trackCatalog = _catalogService.LoadTrackCatalog(acRoot);
        _tracksByKey = trackCatalog
            .GroupBy(t => t.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        if (!_careerService.HasActivePackage && _catalog.Count > 0 && _careerService.EnsureStarterBudget(_catalog.Min(c => c.Price)))
        {
            _log.Info($"Adjusted starting budget to {_careerService.Profile.Credits:N0} Cr to match installed cars.");
        }

        CarCombo.Items.Clear();
        foreach (var car in _pathService.ListCars(acRoot))
        {
            if (TuningService.IsTuningCloneId(car))
            {
                continue;
            }

            CarCombo.Items.Add(car);
        }

        var tracks = _pathService.ListTracks(acRoot);
        _installedTrackKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var trackId in tracks)
        {
            var configs = _pathService.ListTrackConfigs(acRoot, trackId);
            if (configs.Count == 0)
            {
                _installedTrackKeys.Add(trackId);
            }
            else
            {
                foreach (var cfg in configs)
                {
                    _installedTrackKeys.Add($"{trackId}/{cfg}");
                }
            }
        }

        PopulateCombo(TrackCombo, tracks);
        PopulateCombo(CareerTrackCombo, tracks);

        var weathers = _pathService.ListWeathers(acRoot);
        _weathers = weathers;
        _defaultWeatherId = _pathService.GetDefaultWeatherId(acRoot);
        PopulateCombo(CareerWeatherCombo, weathers, preferred: _defaultWeatherId);

        if (CarCombo.Items.Count > 0)
        {
            CarCombo.SelectedIndex = 0;
        }

        LoadTrackConfigs(TrackCombo.SelectedItem as string, ConfigCombo);
        LoadTrackConfigs(CareerTrackCombo.SelectedItem as string, CareerConfigCombo);

        RefreshAllCareerViews();
    }

    private static void PopulateCombo(ComboBox combo, IReadOnlyList<string> items, string? preferred = null)
    {
        combo.Items.Clear();
        foreach (var item in items)
        {
            combo.Items.Add(item);
        }

        if (combo.Items.Count == 0)
        {
            return;
        }

        if (!string.IsNullOrEmpty(preferred))
        {
            var match = items.ToList().FindIndex(i => string.Equals(i, preferred, StringComparison.OrdinalIgnoreCase));
            if (match >= 0)
            {
                combo.SelectedIndex = match;
                return;
            }
        }

        combo.SelectedIndex = 0;
    }

    private void LoadTrackConfigs(string? trackId, ComboBox targetConfigCombo)
    {
        targetConfigCombo.Items.Clear();

        if (trackId is null)
        {
            targetConfigCombo.IsEnabled = false;
            return;
        }

        var configs = _pathService.ListTrackConfigs(AcPathBox.Text.Trim(), trackId);
        if (configs.Count == 0)
        {
            targetConfigCombo.Items.Add(DefaultLayoutLabel);
            targetConfigCombo.SelectedIndex = 0;
            targetConfigCombo.IsEnabled = false;
            return;
        }

        foreach (var config in configs)
        {
            targetConfigCombo.Items.Add(config);
        }

        targetConfigCombo.IsEnabled = true;
        targetConfigCombo.SelectedIndex = 0;
    }

    private void RefreshAllCareerViews(string? selectCarId = null)
    {
        var hasPack = _careerService.HasActivePackage;
        PackageCareerPanel.Visibility = hasPack ? Visibility.Visible : Visibility.Collapsed;
        StandaloneCareerPanel.Visibility = hasPack ? Visibility.Collapsed : Visibility.Visible;
        BuyAftermarketButton.Visibility = hasPack ? Visibility.Visible : Visibility.Collapsed;

        RefreshCareerStatus();
        RefreshGarageViews(selectCarId);
        RefreshDealershipGrid();
        RefreshHistoryGrid();

        if (hasPack)
        {
            var selectedChampId = (ChampionshipsList.SelectedItem as ChampionshipListItem)?.Entry.Definition.Id;
            RefreshChampionshipsList(selectedChampId);
            RefreshSelectedChampionshipDetails();
        }
        else
        {
            UpdateCareerLaunchEnabled();
        }

        RefreshGraphicalView(selectCarId);
    }

    private void RefreshCareerStatus()
    {
        var p = _careerService.Profile;
        if (!DriverNameBox.IsFocused)
        {
            DriverNameBox.Text = p.DriverName;
        }

        CreditsText.Text = $"{p.Credits:N0} Cr";
        DealershipCreditsText.Text = $"Available: {p.Credits:N0} Cr";
        GarageCountText.Text = $"Garage: {p.OwnedCars.Count} car(s)";
        RecordText.Text = $"{p.RacesCompleted} Races | {p.Wins} Wins | {p.Podiums} Podiums";
        EarningsText.Text = $"Total Earned: {p.TotalEarnings:N0} Cr";
    }

    private void RefreshGarageViews(string? selectCarId = null)
    {
        var items = BuildGarageItems();
        PopulateGarageCarCombo(CareerCarCombo, items, selectCarId);
        PopulateGarageCarCombo(ChampCarCombo, items, selectCarId);

        NoOwnedCarsBanner.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        LoadSkinsForCarCombo(CareerCarCombo, CareerSkinCombo);
        LoadSkinsForCarCombo(ChampCarCombo, ChampSkinCombo);
        RefreshGarageGrid(selectCarId);
    }

    private void PopulateGarageCarCombo(ComboBox combo, List<GarageCarItem> items, string? selectCarId)
    {
        var previousSelectedId = selectCarId ?? (combo.SelectedItem as GarageCarItem)?.CarId;
        _suppressUiEvents = true;
        try
        {
            combo.Items.Clear();
            foreach (var item in items)
            {
                combo.Items.Add(item);
            }

            if (items.Count > 0)
            {
                var idx = previousSelectedId is not null
                    ? items.FindIndex(i => string.Equals(i.CarId, previousSelectedId, StringComparison.OrdinalIgnoreCase))
                    : 0;
                combo.SelectedIndex = idx >= 0 ? idx : 0;
            }
        }
        finally
        {
            _suppressUiEvents = false;
        }
    }

    private void RefreshGarageGrid(string? selectCarId = null)
    {
        var items = BuildGarageItems();
        GarageGrid.ItemsSource = items;

        if (!string.IsNullOrEmpty(selectCarId))
        {
            var match = items.FirstOrDefault(i => string.Equals(i.CarId, selectCarId, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                GarageGrid.SelectedItem = match;
            }
        }
    }

    private List<GarageCarItem> BuildGarageItems()
    {
        var list = new List<GarageCarItem>(_careerService.Profile.OwnedCars.Count);
        var packCarsById = GetPackCarsById();

        foreach (var owned in _careerService.Profile.OwnedCars)
        {
            _catalogById.TryGetValue(owned.CarId, out var info);
            packCarsById.TryGetValue(owned.CarId, out var packCar);

            var displayName = !string.IsNullOrWhiteSpace(packCar?.DisplayName)
                ? packCar.DisplayName
                : (info?.DisplayName ?? owned.CarId);
            var brand = !string.IsNullOrWhiteSpace(packCar?.Brand) ? packCar.Brand : (info?.Brand ?? string.Empty);
            var carClass = !string.IsNullOrWhiteSpace(packCar?.CarClass) ? packCar.CarClass : (info?.CarClass ?? "-");
            var bhpText = packCar?.Bhp.HasValue == true
                ? $"{packCar.Bhp.Value} bhp"
                : (info?.BhpText ?? "-");

            var catalogPrice = packCar?.Price ?? info?.Price ?? owned.PurchasePrice;
            var sellValue = _careerService.GetSellValue(owned, catalogPrice);

            list.Add(new GarageCarItem
            {
                CarId = owned.CarId,
                DisplayName = displayName,
                Brand = brand,
                CarClass = carClass,
                BhpText = bhpText,
                AcquiredFrom = owned.AcquiredFrom,
                PreferredSkinId = owned.PreferredSkinId,
                Races = owned.Races,
                Wins = owned.Wins,
                BestFinishDisplay = owned.BestFinish.HasValue ? $"P{owned.BestFinish.Value}" : "-",
                SellValueDisplay = $"{sellValue:N0} Cr",
                AvailableSkins = info?.AvailableSkins ?? Array.Empty<string>(),
                CatalogPrice = catalogPrice,
                Tuning = owned.Tuning
            });
        }

        return list;
    }

    private void LoadSkinsForCarCombo(ComboBox carCombo, ComboBox skinCombo)
    {
        _suppressUiEvents = true;
        try
        {
            skinCombo.Items.Clear();

            if (carCombo.SelectedItem is not GarageCarItem selected || selected.AvailableSkins.Count == 0)
            {
                skinCombo.IsEnabled = false;
                return;
            }

            foreach (var skin in selected.AvailableSkins)
            {
                skinCombo.Items.Add(skin);
            }

            skinCombo.IsEnabled = true;
            var preferredIdx = selected.AvailableSkins
                .ToList()
                .FindIndex(s => string.Equals(s, selected.PreferredSkinId, StringComparison.OrdinalIgnoreCase));
            skinCombo.SelectedIndex = preferredIdx >= 0 ? preferredIdx : 0;
        }
        finally
        {
            _suppressUiEvents = false;
        }
    }

    private void RefreshChampionshipsList(string? selectChampId = null)
    {
        var pkg = _careerService.ActivePackage;
        if (pkg is null)
        {
            ChampionshipsList.ItemsSource = null;
            return;
        }

        var items = pkg.Championships.Select(entry =>
        {
            _careerService.Profile.ChampionshipProgress.TryGetValue(entry.Definition.Id, out var prog);
            return new ChampionshipListItem(entry, prog);
        }).ToList();

        _suppressUiEvents = true;
        try
        {
            ChampionshipsList.ItemsSource = items;
            if (items.Count > 0)
            {
                var match = selectChampId is not null
                    ? items.FirstOrDefault(i => string.Equals(i.Entry.Definition.Id, selectChampId, StringComparison.OrdinalIgnoreCase))
                    : null;
                ChampionshipsList.SelectedItem = match ?? items[0];
            }
        }
        finally
        {
            _suppressUiEvents = false;
        }
    }

    private void RefreshSelectedChampionshipDetails()
    {
        if (ChampionshipsList.SelectedItem is not ChampionshipListItem item)
        {
            ChampTitleText.Text = "Select a championship";
            ChampDescText.Text = string.Empty;
            ChampConditionsText.Text = string.Empty;
            ChampPrizeText.Text = string.Empty;
            ChampRacesGrid.ItemsSource = null;
            ChampStandingsBox.Visibility = Visibility.Collapsed;
            ChampAbandonButton.Visibility = Visibility.Collapsed;
            ChampLaunchButton.IsEnabled = false;
            return;
        }

        var def = item.Entry.Definition;
        _careerService.Profile.ChampionshipProgress.TryGetValue(def.Id, out var progress);
        var activeRun = progress?.ActiveRun;

        ChampTitleText.Text = $"{def.Name} ({def.Category}, Difficulty {def.Difficulty})";
        ChampDescText.Text = string.IsNullOrWhiteSpace(def.Description) ? "No description." : def.Description;

        var prizeCarText = def.PrizeCar.Mode == PrizeCarMode.None || def.PrizeCar.CarIds.Count == 0
            ? "No prize car"
            : $"Prize Car (P{def.PrizeCar.MinPosition}+): {def.PrizeCar.Mode} ({string.Join(", ", def.PrizeCar.CarIds)})";
        ChampPrizeText.Text = $"1st: {def.PrizeMoney.First:N0} Cr | 2nd: {def.PrizeMoney.Second:N0} Cr | 3rd: {def.PrizeMoney.Third:N0} Cr • {prizeCarText}";

        var nextRaceIndex = activeRun?.NextRaceIndex ?? 0;
        var nextRace = nextRaceIndex >= 0 && nextRaceIndex < def.Races.Count ? def.Races[nextRaceIndex] : null;
        var effectiveConditions = nextRace?.OverrideEntryConditions ?? def.EntryConditions;
        ChampConditionsText.Text = $"Entry Rules: {FormatEntryConditions(effectiveConditions)}";

        var raceRows = def.Races.Select((race, idx) =>
        {
            var done = activeRun is not null && idx < activeRun.CompletedRaces.Count
                ? activeRun.CompletedRaces[idx]
                : null;
            var status = done is not null
                ? $"P{done.Position} (+{done.PointsEarned} pts)"
                : (idx == nextRaceIndex ? "NEXT" : "Pending");
            return new ChampionshipRaceRow(idx + 1, race, status);
        }).ToList();
        ChampRacesGrid.ItemsSource = raceRows;

        if (activeRun is not null)
        {
            ChampStandingsBox.Visibility = Visibility.Visible;
            ChampAbandonButton.Visibility = Visibility.Visible;
            ChampStandingsGrid.ItemsSource = BuildStandingsRows(activeRun);

            _suppressUiEvents = true;
            try
            {
                foreach (var carItem in ChampCarCombo.Items.OfType<GarageCarItem>())
                {
                    if (string.Equals(carItem.CarId, activeRun.CarId, StringComparison.OrdinalIgnoreCase))
                    {
                        ChampCarCombo.SelectedItem = carItem;
                        break;
                    }
                }
            }
            finally
            {
                _suppressUiEvents = false;
            }

            ChampCarCombo.IsEnabled = false;
            LoadSkinsForCarCombo(ChampCarCombo, ChampSkinCombo);
        }
        else
        {
            ChampStandingsBox.Visibility = Visibility.Collapsed;
            ChampAbandonButton.Visibility = Visibility.Collapsed;
            ChampCarCombo.IsEnabled = true;
        }

        UpdateChampionshipEligibilityAndLaunch();
    }

    private void UpdateChampionshipEligibilityAndLaunch()
    {
        if (ChampionshipsList.SelectedItem is not ChampionshipListItem item)
        {
            ChampEligibilityText.Text = string.Empty;
            ChampLaunchButton.IsEnabled = false;
            return;
        }

        var def = item.Entry.Definition;
        _careerService.Profile.ChampionshipProgress.TryGetValue(def.Id, out var progress);
        var nextIndex = progress?.ActiveRun?.NextRaceIndex ?? 0;

        if (def.Races.Count == 0 || nextIndex >= def.Races.Count)
        {
            ChampEligibilityText.Foreground = IneligibleBrush;
            ChampEligibilityText.Text = "This championship has no races configured.";
            ChampLaunchButton.IsEnabled = false;
            return;
        }

        var nextRace = def.Races[nextIndex];
        ChampLaunchButton.Content = $"Launch Race {nextIndex + 1}/{def.Races.Count}: {nextRace.Name}";

        if (_catalogById.Count == 0)
        {
            ChampEligibilityText.Foreground = IneligibleBrush;
            ChampEligibilityText.Text = "Select a valid Assetto Corsa folder first.";
            ChampLaunchButton.IsEnabled = false;
            return;
        }

        if (ChampCarCombo.SelectedItem is not GarageCarItem carItem)
        {
            ChampEligibilityText.Foreground = IneligibleBrush;
            ChampEligibilityText.Text = "No owned car selected. Buy a car from the Dealership first.";
            ChampLaunchButton.IsEnabled = false;
            return;
        }

        if (!_catalogById.TryGetValue(carItem.CarId, out var installedCar))
        {
            ChampEligibilityText.Foreground = IneligibleBrush;
            ChampEligibilityText.Text = $"Selected car '{carItem.CarId}' is not installed in Assetto Corsa.";
            ChampLaunchButton.IsEnabled = false;
            return;
        }

        var trackKey = string.IsNullOrEmpty(nextRace.TrackConfigId)
            ? nextRace.TrackId
            : $"{nextRace.TrackId}/{nextRace.TrackConfigId}";
        if (string.IsNullOrWhiteSpace(nextRace.TrackId) || !_installedTrackKeys.Contains(trackKey))
        {
            ChampEligibilityText.Foreground = IneligibleBrush;
            ChampEligibilityText.Text = $"Track '{trackKey}' for '{nextRace.Name}' is not installed in Assetto Corsa.";
            ChampLaunchButton.IsEnabled = false;
            return;
        }

        var conditions = nextRace.OverrideEntryConditions ?? def.EntryConditions;
        GetPackCarsById().TryGetValue(carItem.CarId, out var packCar);
        var eligibility = _eligibilityService.Check(carItem.CarId, conditions, packCar, installedCar);

        if (eligibility.IsEligible)
        {
            ChampEligibilityText.Foreground = EligibleBrush;
            ChampEligibilityText.Text = $"Eligible: {carItem.DisplayName} meets all entry conditions.";
            ChampLaunchButton.IsEnabled = true;
        }
        else
        {
            ChampEligibilityText.Foreground = IneligibleBrush;
            ChampEligibilityText.Text = $"Ineligible: {eligibility.Summary}";
            ChampLaunchButton.IsEnabled = false;
        }
    }

    private List<StandingRow> BuildStandingsRows(ActiveChampionshipRun run)
    {
        var entries = new List<(string Name, int Points, bool IsPlayer)>
        {
            (_careerService.Profile.DriverName, run.PlayerPoints, true)
        };

        foreach (var kv in run.AiPoints)
        {
            entries.Add((kv.Key, kv.Value, false));
        }

        return entries
            .OrderByDescending(e => e.Points)
            .ThenByDescending(e => e.IsPlayer)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .Select((e, idx) => new StandingRow(idx + 1, e.IsPlayer ? $"{e.Name} (YOU)" : e.Name, e.Points))
            .ToList();
    }

    private void RefreshDealershipGrid()
    {
        var query = DealershipSearchBox.Text.Trim();

        if (_careerService.ActivePackage is { } pkg)
        {
            var rows = new List<DealershipRow>();
            foreach (var entry in pkg.CarList.Cars)
            {
                _catalogById.TryGetValue(entry.CarId, out var installed);
                var displayName = !string.IsNullOrWhiteSpace(entry.DisplayName)
                    ? entry.DisplayName
                    : (installed?.DisplayName ?? entry.CarId);
                var brand = !string.IsNullOrWhiteSpace(entry.Brand) ? entry.Brand : (installed?.Brand ?? string.Empty);
                var carClass = !string.IsNullOrWhiteSpace(entry.CarClass) ? entry.CarClass : (installed?.CarClass ?? "-");

                if (!string.IsNullOrEmpty(query)
                    && !displayName.Contains(query, StringComparison.OrdinalIgnoreCase)
                    && !brand.Contains(query, StringComparison.OrdinalIgnoreCase)
                    && !carClass.Contains(query, StringComparison.OrdinalIgnoreCase)
                    && !entry.CarId.Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                rows.Add(new DealershipRow(entry, installed, _careerService.OwnsCar(entry.CarId)));
            }

            DealershipGrid.ItemsSource = rows;
        }
        else
        {
            var filtered = _catalog.Where(c =>
                string.IsNullOrEmpty(query)
                || c.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
                || c.Brand.Contains(query, StringComparison.OrdinalIgnoreCase)
                || c.CarClass.Contains(query, StringComparison.OrdinalIgnoreCase)
                || c.CarId.Contains(query, StringComparison.OrdinalIgnoreCase));

            var rows = filtered.Select(c => new DealershipRow(c, _careerService.OwnsCar(c.CarId))).ToList();
            DealershipGrid.ItemsSource = rows;
        }

        UpdateDealershipSelectionUi();
    }

    private void UpdateDealershipSelectionUi()
    {
        if (DealershipGrid.SelectedItem is not DealershipRow row)
        {
            BuyCarButton.IsEnabled = false;
            BuyAftermarketButton.IsEnabled = false;
            DealershipSelectionText.Text = "Select a car from the catalog to purchase.";
            return;
        }

        if (row.IsOwned)
        {
            BuyCarButton.IsEnabled = false;
            BuyAftermarketButton.IsEnabled = false;
            DealershipSelectionText.Text = $"{row.DisplayName} is already in your garage.";
            return;
        }

        if (row.InstalledCar is null)
        {
            BuyCarButton.IsEnabled = false;
            BuyAftermarketButton.IsEnabled = false;
            DealershipSelectionText.Text = $"{row.DisplayName} ({row.CarId}) is not installed in your Assetto Corsa folder.";
            return;
        }

        if (_careerService.HasActivePackage && row.CareerEntry is { } entry)
        {
            if (entry.Availability == CarAvailability.PrizeOnly)
            {
                BuyCarButton.IsEnabled = false;
                BuyAftermarketButton.IsEnabled = false;
                DealershipSelectionText.Text = $"{row.DisplayName} is a Prize-Only car — win it in a championship!";
                return;
            }

            var canBuyNew = entry.CanBuyNew && _careerService.Profile.Credits >= entry.Price;
            var canBuyUsed = entry.CanBuyAftermarket && _careerService.Profile.Credits >= entry.EffectiveAftermarketPrice;

            BuyCarButton.IsEnabled = canBuyNew;
            BuyAftermarketButton.IsEnabled = canBuyUsed;

            var parts = new List<string>();
            if (entry.CanBuyNew)
            {
                parts.Add($"New: {entry.Price:N0} Cr");
            }
            if (entry.CanBuyAftermarket)
            {
                parts.Add($"Aftermarket: {entry.EffectiveAftermarketPrice:N0} Cr");
            }

            DealershipSelectionText.Text = $"{row.DisplayName} — {string.Join(" | ", parts)}";
            return;
        }

        BuyAftermarketButton.IsEnabled = false;
        var price = row.InstalledCar.Price;
        var canAfford = _careerService.Profile.Credits >= price;
        BuyCarButton.IsEnabled = canAfford;
        DealershipSelectionText.Text = canAfford
            ? $"Buy {row.DisplayName} for {price:N0} Cr."
            : $"Need {price - _careerService.Profile.Credits:N0} more Cr to buy {row.DisplayName}.";
    }

    private void RefreshHistoryGrid()
    {
        var rows = _careerService.Profile.RaceHistory.Select(r => new HistoryRow(r)).ToList();
        HistoryGrid.ItemsSource = rows;
    }

    private void UpdateCareerLaunchEnabled()
    {
        CareerLaunchButton.IsEnabled = CareerCarCombo.SelectedItem is GarageCarItem
                                       && CareerTrackCombo.SelectedItem is string
                                       && _catalog.Count > 0;
    }

    private void UpdateEstimatedPurse()
    {
        if (EstPurseText is null)
        {
            return;
        }

        if (!int.TryParse(CareerLapsBox.Text.Trim(), out var laps)
            || !int.TryParse(CareerAiCountBox.Text.Trim(), out var aiCount)
            || !int.TryParse(CareerAiLevelBox.Text.Trim(), out var aiLevel)
            || laps < 1 || laps > 99
            || aiCount < 0 || aiCount > 19
            || aiLevel < 50 || aiLevel > 100)
        {
            EstPurseText.Text = "Est. 1st Prize: -- Cr";
            return;
        }

        var purse = _rewardCalculator.EstimateFirstPlacePurse(laps, aiCount, aiLevel);
        EstPurseText.Text = aiCount == 0
            ? $"Est. Solo Payout: {purse:N0} Cr (add AI for race rewards)"
            : $"Est. 1st Prize: {purse:N0} Cr (+15% Fastest Lap bonus)";
    }

    private async void ChampLaunchButton_Click(object sender, RoutedEventArgs e)
    {
        if (ChampionshipsList.SelectedItem is not ChampionshipListItem champItem
            || ChampCarCombo.SelectedItem is not GarageCarItem carItem)
        {
            return;
        }

        var def = champItem.Entry.Definition;
        var run = _careerService.StartOrResumeChampionship(def, carItem.CarId);
        if (run.NextRaceIndex < 0 || run.NextRaceIndex >= def.Races.Count)
        {
            _log.Error("No remaining races in this championship.");
            return;
        }

        var race = def.Races[run.NextRaceIndex];
        _careerService.UpdateDriverName(DriverNameBox.Text);

        var acRoot = AcPathBox.Text.Trim();
        var skinId = ChampSkinCombo.SelectedItem as string ?? carItem.AvailableSkins.FirstOrDefault() ?? string.Empty;
        var weatherId = string.IsNullOrWhiteSpace(race.WeatherId)
            ? _pathService.GetDefaultWeatherId(acRoot)
            : race.WeatherId;

        var aiOpponents = BuildAiOpponents(race, carItem.CarId, carItem.AvailableSkins);

        var config = new TestRaceConfig
        {
            CarId = ResolveRaceCarId(carItem.CarId),
            RecordedCarId = carItem.CarId,
            SkinId = skinId,
            TrackId = race.TrackId,
            TrackConfigId = race.TrackConfigId,
            WeatherId = weatherId,
            Laps = Math.Clamp(race.Laps, 1, 99),
            AiCount = Math.Clamp(race.AiCount, 0, 19),
            AiLevel = Math.Clamp(race.AiLevel, 50, 100),
            AiAggression = Math.Clamp(race.AiAggression, 0, 100),
            StartingPosition = Math.Clamp(race.StartingPosition, 1, 1 + Math.Clamp(race.AiCount, 0, 19)),
            DriverName = _careerService.Profile.DriverName,
            SessionName = $"{def.Name} - {race.Name}",
            SunAngle = TimeOfDayHelper.ToSunAngle(race.TimeOfDay, race.SunAngle),
            TimeMultiplier = race.TimeMultiplier,
            AmbientTempC = race.AmbientTempC,
            RoadTempC = race.RoadTempC,
            WindSpeedMinKmh = race.WindSpeedMinKmh,
            WindSpeedMaxKmh = race.WindSpeedMaxKmh,
            WindDirectionDeg = race.WindDirectionDeg,
            TrackGripPercent = race.TrackGripPercent,
            AvailableSkins = carItem.AvailableSkins,
            AiOpponents = aiOpponents
        };

        await LaunchRaceAsync(
            config,
            isCareerRace: true,
            carDisplayName: carItem.DisplayName,
            championshipContext: new ChampionshipRaceContext(def, race));
    }

    private List<AiOpponentSlot> BuildAiOpponents(ChampionshipRace race, string playerCarId, IReadOnlyList<string> playerSkins)
    {
        var aiCount = Math.Clamp(race.AiCount, 0, 19);
        var slots = new List<AiOpponentSlot>(aiCount);
        var installedPool = race.OpponentCarIds
            .Where(id => _catalogById.ContainsKey(id))
            .ToList();

        for (var i = 1; i <= aiCount; i++)
        {
            var carId = installedPool.Count > 0
                ? installedPool[(i - 1) % installedPool.Count]
                : playerCarId;

            var skins = _catalogById.TryGetValue(carId, out var info)
                ? info.AvailableSkins
                : playerSkins;
            var skinId = skins.Count > 0 ? skins[i % skins.Count] : string.Empty;

            slots.Add(new AiOpponentSlot(carId, skinId, $"AI Driver {i}"));
        }

        return slots;
    }

    private async void CareerLaunchButton_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseRaceNumbers(CareerLapsBox.Text, CareerAiCountBox.Text, CareerAiLevelBox.Text,
                out var laps, out var aiCount, out var aiLevel))
        {
            return;
        }

        if (CareerCarCombo.SelectedItem is not GarageCarItem carItem)
        {
            _log.Error("Select an owned car from your garage first.");
            return;
        }

        var trackId = CareerTrackCombo.SelectedItem as string;
        if (string.IsNullOrEmpty(trackId))
        {
            _log.Error("No track selected.");
            return;
        }

        _careerService.UpdateDriverName(DriverNameBox.Text);

        var acRoot = AcPathBox.Text.Trim();
        var selectedLayout = CareerConfigCombo.SelectedItem as string;
        var trackConfigId = string.IsNullOrEmpty(selectedLayout) || selectedLayout == DefaultLayoutLabel
            ? string.Empty
            : selectedLayout;
        var skinId = CareerSkinCombo.SelectedItem as string ?? carItem.AvailableSkins.FirstOrDefault() ?? string.Empty;
        var weatherId = CareerWeatherCombo.SelectedItem as string ?? _pathService.GetDefaultWeatherId(acRoot);

        var totalCars = 1 + aiCount;
        var startingPosition = (CareerStartPosCombo.SelectedItem as string) switch
        {
            StartPoleLabel => 1,
            StartMidLabel => Math.Max(1, (totalCars + 1) / 2),
            _ => totalCars
        };

        var config = new TestRaceConfig
        {
            CarId = ResolveRaceCarId(carItem.CarId),
            RecordedCarId = carItem.CarId,
            SkinId = skinId,
            TrackId = trackId,
            TrackConfigId = trackConfigId,
            WeatherId = weatherId,
            Laps = laps,
            AiCount = aiCount,
            AiLevel = aiLevel,
            StartingPosition = startingPosition,
            DriverName = _careerService.Profile.DriverName,
            SessionName = "Career Race",
            AvailableSkins = carItem.AvailableSkins
        };

        await LaunchRaceAsync(config, isCareerRace: true, carDisplayName: carItem.DisplayName);
    }

    private async void LaunchButton_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseRaceNumbers(LapsBox.Text, AiCountBox.Text, AiLevelBox.Text,
                out var laps, out var aiCount, out var aiLevel))
        {
            return;
        }

        var acRoot = AcPathBox.Text.Trim();
        var carId = CarCombo.SelectedItem as string;
        var trackId = TrackCombo.SelectedItem as string;
        if (string.IsNullOrEmpty(carId) || string.IsNullOrEmpty(trackId))
        {
            _log.Error("Select a car and track first.");
            return;
        }

        var selectedLayout = ConfigCombo.SelectedItem as string;
        var trackConfigId = string.IsNullOrEmpty(selectedLayout) || selectedLayout == DefaultLayoutLabel
            ? string.Empty
            : selectedLayout;
        var skins = _pathService.ListCarSkins(acRoot, carId);

        var config = new TestRaceConfig
        {
            CarId = carId,
            SkinId = skins.FirstOrDefault() ?? string.Empty,
            TrackId = trackId,
            TrackConfigId = trackConfigId,
            WeatherId = _pathService.GetDefaultWeatherId(acRoot),
            Laps = laps,
            AiCount = aiCount,
            AiLevel = aiLevel,
            AvailableSkins = skins
        };

        await LaunchRaceAsync(config, isCareerRace: false, carDisplayName: carId);
    }

    private bool TryParseRaceNumbers(
        string lapsText,
        string aiCountText,
        string aiLevelText,
        out int laps,
        out int aiCount,
        out int aiLevel)
    {
        laps = 0;
        aiCount = 0;
        aiLevel = 0;

        if (!int.TryParse(lapsText.Trim(), out laps) || laps < 1 || laps > 99)
        {
            _log.Error("Laps must be a number between 1 and 99.");
            return false;
        }

        if (!int.TryParse(aiCountText.Trim(), out aiCount) || aiCount < 0 || aiCount > 19)
        {
            _log.Error("AI Cars must be a number between 0 and 19.");
            return false;
        }

        if (!int.TryParse(aiLevelText.Trim(), out aiLevel) || aiLevel < 50 || aiLevel > 100)
        {
            _log.Error("AI Level must be a number between 50 and 100.");
            return false;
        }

        return true;
    }

    private async Task LaunchRaceAsync(
        TestRaceConfig config,
        bool isCareerRace,
        string carDisplayName,
        ChampionshipRaceContext? championshipContext = null)
    {
        try
        {
            var acRoot = AcPathBox.Text.Trim();
            _iniWriter.Write(config);

            var layoutDisplay = string.IsNullOrEmpty(config.TrackConfigId) ? DefaultLayoutLabel : config.TrackConfigId;
            var modeLabel = championshipContext is not null
                ? $"Championship ({championshipContext.Championship.Name})"
                : (isCareerRace ? "Career" : "Test");
            _log.Info($"race.ini written to {_iniWriter.GetRaceIniPath()}");
            _log.Info($"{modeLabel} session: {carDisplayName} (skin: '{config.SkinId}') @ {config.TrackId}/{layoutDisplay}, weather: {config.WeatherId}, {config.Laps} lap(s), {config.AiCount} AI @ {config.AiLevel}%, P{config.StartingPosition}.");

            var starterExe = _launcher.ResolveStarterExe(acRoot)
                               ?? throw new InvalidOperationException("Neither acs.exe nor AssettoCorsa.exe found in the AC folder.");

            _monitorCts?.Cancel();
            _monitorCts?.Dispose();
            _monitorCts = new CancellationTokenSource();
            var ct = _monitorCts.Token;

            var lastSnapshot = _resultReader.CaptureSnapshot();
            using var process = _launcher.Launch(acRoot, starterExe);
            var exeName = Path.GetFileName(starterExe);
            _log.Info($"Started {exeName} (PID {process.Id}).");

            await MonitorSessionAsync(process, exeName, lastSnapshot, config, isCareerRace, carDisplayName, championshipContext, ct);
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer launch.
        }
        catch (Exception ex)
        {
            _log.Error(ex.Message);
        }
    }

    private async Task MonitorSessionAsync(
        Process process,
        string exeName,
        RaceResultReader.FileSnapshot lastSnapshot,
        TestRaceConfig config,
        bool isCareerRace,
        string carDisplayName,
        ChampionshipRaceContext? championshipContext,
        CancellationToken ct)
    {
        var resultLogged = false;
        var careerRewardApplied = false;
        DateTime? resultDetectedAtUtc = null;
        var hungWarningLogged = false;

        while (!ct.IsCancellationRequested)
        {
            var currentSnapshot = _resultReader.CaptureSnapshot();
            var fileChanged = (!lastSnapshot.Existed && currentSnapshot.Existed)
                              || currentSnapshot.LastWriteTimeUtc > lastSnapshot.LastWriteTimeUtc
                              || currentSnapshot.Length != lastSnapshot.Length;

            if (fileChanged)
            {
                await Task.Delay(300, ct);
                if (TryLogUpdatedResult(ref lastSnapshot, config, isCareerRace, carDisplayName, championshipContext, ref careerRewardApplied))
                {
                    resultLogged = true;
                    resultDetectedAtUtc ??= DateTime.UtcNow;
                }
            }

            if (process.HasExited)
            {
                await Task.Delay(300, ct);
                if (TryLogUpdatedResult(ref lastSnapshot, config, isCareerRace, carDisplayName, championshipContext, ref careerRewardApplied))
                {
                    resultLogged = true;
                }

                if (process.ExitCode == 0)
                {
                    _log.Info($"{exeName} exited normally (code 0).");
                    if (!resultLogged)
                    {
                        _log.Info("No updated race_out.json found (session exited before completion).");
                    }
                }
                else
                {
                    _log.Error($"{exeName} exited with code {process.ExitCode}. Check Documents\\Assetto Corsa\\logs\\log.txt or the latest .report file for details.");
                }

                return;
            }

            if (resultLogged && !hungWarningLogged && resultDetectedAtUtc.HasValue
                && (DateTime.UtcNow - resultDetectedAtUtc.Value).TotalSeconds >= 5)
            {
                hungWarningLogged = true;
                _log.Info($"race_out.json already captured; {exeName} (PID {process.Id}) is still running in the background.");
            }

            await Task.Delay(500, ct);
        }
    }

    private bool TryLogUpdatedResult(
        ref RaceResultReader.FileSnapshot lastSnapshot,
        TestRaceConfig config,
        bool isCareerRace,
        string carDisplayName,
        ChampionshipRaceContext? championshipContext,
        ref bool careerRewardApplied)
    {
        try
        {
            var result = _resultReader.TryReadUpdatedResult(lastSnapshot);
            if (result is null)
            {
                return false;
            }

            lastSnapshot = _resultReader.CaptureSnapshot();
            LogRaceResult(result);

            if (isCareerRace && !careerRewardApplied && result.Standings.Count > 0)
            {
                careerRewardApplied = true;
                var outcome = _careerService.RecordRaceResult(
                    config,
                    carDisplayName,
                    result,
                    championshipContext?.Championship,
                    championshipContext?.Race,
                    _catalogById);

                _log.Info($"Career reward: {outcome.Breakdown.Summary} (Balance: {_careerService.Profile.Credits:N0} Cr)");

                if (outcome.ChampionshipCompletion is { } champ)
                {
                    var prizeText = champ.PrizeMoney > 0 ? $", +{champ.PrizeMoney:N0} Cr prize money" : string.Empty;
                    var carText = !string.IsNullOrWhiteSpace(champ.PrizeCarId) ? $", Prize Car won: {champ.PrizeCarId}" : string.Empty;
                    _log.Info($"Championship complete: {champ.ChampionshipName} — Finished P{champ.FinalStanding} ({champ.TotalPoints} pts){prizeText}{carText}!");
                }

                RefreshAllCareerViews(selectCarId: config.EffectiveCarId);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return false;
        }
        catch (Exception ex)
        {
            _log.Error($"Failed to parse race_out.json: {ex.Message}");
            lastSnapshot = _resultReader.CaptureSnapshot();
            return true;
        }
    }

    private void LogRaceResult(RaceResult result)
    {
        if (result.Standings.Count == 0)
        {
            _log.Info("race_out.json updated, but contained no driver standings.");
            return;
        }

        if (!string.IsNullOrWhiteSpace(result.RawRaceResultInfo))
        {
            _log.Info($"[Debug] {result.RawRaceResultInfo}");
        }

        if (result.PlayerResult is { } player)
        {
            _log.Info($"Result: P{player.Position}/{result.Standings.Count} — Laps: {player.LapsCompleted}, Best: {RaceResultReader.FormatLapTime(player.BestLapMs)}, Total: {RaceResultReader.FormatLapTime(player.TotalTimeMs)}");
        }

        foreach (var entry in result.Standings)
        {
            var marker = entry.IsPlayer ? " (YOU)" : string.Empty;
            _log.Info($"  #{entry.Position} {entry.DriverName}{marker} | Laps: {entry.LapsCompleted} | Best: {RaceResultReader.FormatLapTime(entry.BestLapMs)} | Total: {RaceResultReader.FormatLapTime(entry.TotalTimeMs)}");
        }
    }

    private Dictionary<string, CareerCarEntry> GetPackCarsById()
    {
        if (_careerService.ActivePackage is null)
        {
            return new Dictionary<string, CareerCarEntry>(StringComparer.OrdinalIgnoreCase);
        }

        var map = new Dictionary<string, CareerCarEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var car in _careerService.ActivePackage.CarList.Cars)
        {
            if (!string.IsNullOrWhiteSpace(car.CarId))
            {
                map[car.CarId] = car;
            }
        }

        return map;
    }

    private int GetCatalogPriceForCar(string carId)
    {
        if (GetPackCarsById().TryGetValue(carId, out var packCar))
        {
            return packCar.Price;
        }

        return _catalogById.TryGetValue(carId, out var info) ? info.Price : 0;
    }

    private static string FormatEntryConditions(RaceEntryConditions c)
    {
        if (!c.HasAnyRestriction)
        {
            return "Open to all cars";
        }

        var parts = new List<string>();
        if (c.AllowedCountries.Count > 0) parts.Add($"Country: {string.Join("/", c.AllowedCountries)}");
        if (c.AllowedBrands.Count > 0) parts.Add($"Brand: {string.Join("/", c.AllowedBrands)}");
        if (c.AllowedClasses.Count > 0) parts.Add($"Class: {string.Join("/", c.AllowedClasses)}");
        if (c.AllowedDrivetrains.Count > 0) parts.Add($"Drivetrain: {string.Join("/", c.AllowedDrivetrains)}");
        if (c.RequiredTags.Count > 0) parts.Add($"Tags: {string.Join("/", c.RequiredTags)}");
        if (c.MinBhp.HasValue || c.MaxBhp.HasValue) parts.Add($"BHP: {c.MinBhp?.ToString() ?? "0"}-{c.MaxBhp?.ToString() ?? "∞"}");
        if (c.MinWeightKg.HasValue || c.MaxWeightKg.HasValue) parts.Add($"Weight: {c.MinWeightKg?.ToString() ?? "0"}-{c.MaxWeightKg?.ToString() ?? "∞"} kg");
        if (c.MinYear.HasValue || c.MaxYear.HasValue) parts.Add($"Year: {c.MinYear?.ToString() ?? "*"}-{c.MaxYear?.ToString() ?? "*"}");
        if (c.AllowedCarIds.Count > 0) parts.Add($"Allowed IDs: {string.Join(", ", c.AllowedCarIds)}");
        if (c.ExcludedCarIds.Count > 0) parts.Add($"Excluded: {string.Join(", ", c.ExcludedCarIds)}");
        return string.Join(" | ", parts);
    }

    private sealed record ChampionshipRaceContext(ChampionshipDefinition Championship, ChampionshipRace Race);

    private sealed class ChampionshipListItem
    {
        public ChampionshipListItem(ChampionshipFileEntry entry, ChampionshipProgress? progress)
        {
            Entry = entry;
            var def = entry.Definition;
            Name = def.Name;
            Subtitle = $"{def.Category} • {def.Races.Count} race(s) • Diff {def.Difficulty}";

            if (progress?.ActiveRun is { } run)
            {
                StatusText = $"In Progress: Race {run.NextRaceIndex + 1}/{def.Races.Count} ({run.PlayerPoints} pts)";
            }
            else if (progress is { Completions: > 0 })
            {
                var best = progress.BestStanding.HasValue ? $"Best P{progress.BestStanding.Value}" : "Completed";
                StatusText = $"{best} ({progress.Completions}x)";
            }
            else
            {
                StatusText = "Not started";
            }
        }

        public ChampionshipFileEntry Entry { get; }
        public string Name { get; }
        public string Subtitle { get; }
        public string StatusText { get; }
    }

    private sealed class ChampionshipRaceRow
    {
        public ChampionshipRaceRow(int number, ChampionshipRace race, string statusDisplay)
        {
            Number = number;
            Name = race.Name;
            TrackDisplay = string.IsNullOrEmpty(race.TrackConfigId)
                ? race.TrackId
                : $"{race.TrackId} ({race.TrackConfigId})";
            Laps = race.Laps;
            AiDisplay = race.AiCount > 0 ? $"{race.AiCount} @ {race.AiLevel}%" : "Solo";
            ConditionsDisplay = $"{race.WeatherId}, {race.TimeOfDay}";
            FirstPrizeDisplay = $"{race.Payouts.First:N0} Cr";
            StatusDisplay = statusDisplay;
        }

        public int Number { get; }
        public string Name { get; }
        public string TrackDisplay { get; }
        public int Laps { get; }
        public string AiDisplay { get; }
        public string ConditionsDisplay { get; }
        public string FirstPrizeDisplay { get; }
        public string StatusDisplay { get; }
    }

    private sealed record StandingRow(int Rank, string DriverName, int Points);

    private sealed class GarageCarItem
    {
        public required string CarId { get; init; }
        public required string DisplayName { get; init; }
        public required string Brand { get; init; }
        public required string CarClass { get; init; }
        public required string BhpText { get; init; }
        public required string AcquiredFrom { get; init; }
        public required string PreferredSkinId { get; init; }
        public required int Races { get; init; }
        public required int Wins { get; init; }
        public required string BestFinishDisplay { get; init; }
        public required string SellValueDisplay { get; init; }
        public required IReadOnlyList<string> AvailableSkins { get; init; }
        public required int CatalogPrice { get; init; }
        public TunedCarState? Tuning { get; init; }

        public string DisplayLabel => string.IsNullOrWhiteSpace(Brand) ? DisplayName : $"{DisplayName} ({Brand})";
        public string PreferredSkinDisplay => string.IsNullOrWhiteSpace(PreferredSkinId) ? "(default)" : PreferredSkinId;
    }

    private sealed class DealershipRow
    {
        public DealershipRow(CarInfo car, bool isOwned)
        {
            InstalledCar = car;
            IsOwned = isOwned;
            CarId = car.CarId;
            DisplayName = car.DisplayName;
            Brand = car.Brand;
            CarClass = car.CarClass;
            BhpText = car.BhpText;
            WeightText = car.WeightText;
            NewPriceDisplay = $"{car.Price:N0} Cr";
            AftermarketPriceDisplay = "-";
            StatusText = isOwned ? "Owned" : string.Empty;
        }

        public DealershipRow(CareerCarEntry entry, CarInfo? installed, bool isOwned)
        {
            CareerEntry = entry;
            InstalledCar = installed;
            IsOwned = isOwned;
            CarId = entry.CarId;
            DisplayName = !string.IsNullOrWhiteSpace(entry.DisplayName)
                ? entry.DisplayName
                : (installed?.DisplayName ?? entry.CarId);
            Brand = !string.IsNullOrWhiteSpace(entry.Brand) ? entry.Brand : (installed?.Brand ?? string.Empty);
            CarClass = !string.IsNullOrWhiteSpace(entry.CarClass) ? entry.CarClass : (installed?.CarClass ?? "-");
            BhpText = entry.Bhp.HasValue ? $"{entry.Bhp.Value} bhp" : (installed?.BhpText ?? "-");
            WeightText = entry.WeightKg.HasValue ? $"{entry.WeightKg.Value} kg" : (installed?.WeightText ?? "-");

            NewPriceDisplay = entry.CanBuyNew ? $"{entry.Price:N0} Cr" : "-";
            AftermarketPriceDisplay = entry.CanBuyAftermarket ? $"{entry.EffectiveAftermarketPrice:N0} Cr" : "-";

            if (isOwned)
            {
                StatusText = "Owned";
            }
            else if (installed is null)
            {
                StatusText = "Not Installed";
            }
            else if (entry.Availability == CarAvailability.PrizeOnly)
            {
                StatusText = "Prize Only";
            }
            else
            {
                StatusText = string.Empty;
            }
        }

        public CareerCarEntry? CareerEntry { get; }
        public CarInfo? InstalledCar { get; }
        public bool IsOwned { get; }
        public string CarId { get; }
        public string StatusText { get; }
        public string DisplayName { get; }
        public string Brand { get; }
        public string CarClass { get; }
        public string BhpText { get; }
        public string WeightText { get; }
        public string NewPriceDisplay { get; }
        public string AftermarketPriceDisplay { get; }
    }

    private sealed class HistoryRow
    {
        public HistoryRow(CareerRaceRecord record)
        {
            DateDisplay = record.CompletedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            EventDisplay = !string.IsNullOrWhiteSpace(record.ChampionshipName)
                ? $"{record.ChampionshipName} — {record.RaceName}"
                : "Single Race";
            CarName = string.IsNullOrWhiteSpace(record.CarName) ? record.CarId : record.CarName;
            TrackDisplay = string.IsNullOrWhiteSpace(record.TrackConfigId)
                ? record.TrackId
                : $"{record.TrackId} ({record.TrackConfigId})";
            FinishDisplay = $"P{record.Position}/{record.TotalDrivers}";
            LapsCompleted = record.LapsCompleted;
            AiDisplay = record.AiCount > 0 ? $"{record.AiCount} @ {record.AiLevel}%" : "Solo";
            BestLapDisplay = RaceResultReader.FormatLapTime(record.BestLapMs);
            FastestLapDisplay = record.FastestLap ? "Yes" : "-";
            RewardDisplay = $"+{record.CreditsEarned:N0} Cr";
        }

        public string DateDisplay { get; }
        public string EventDisplay { get; }
        public string CarName { get; }
        public string TrackDisplay { get; }
        public string FinishDisplay { get; }
        public int LapsCompleted { get; }
        public string AiDisplay { get; }
        public string BestLapDisplay { get; }
        public string FastestLapDisplay { get; }
        public string RewardDisplay { get; }
    }

    // ==================== GRAPHICAL MODE HOST ====================

    private void GraphicalModeButton_Click(object sender, RoutedEventArgs e)
    {
        DebugViewRoot.Visibility = Visibility.Collapsed;
        GraphicalView.Visibility = Visibility.Visible;
        RefreshGraphicalView();
    }

    public void SwitchToDebugMode()
    {
        GraphicalView.Visibility = Visibility.Collapsed;
        DebugViewRoot.Visibility = Visibility.Visible;
    }

    public void BrowseAcFolder() => BrowseButton_Click(this, new RoutedEventArgs());
    public void BrowseCareerPack() => BrowseCareerButton_Click(this, new RoutedEventArgs());
    public void ReloadCareerPack() => ReloadCareerButton_Click(this, new RoutedEventArgs());
    public void UnloadCareerPack() => UnloadCareerButton_Click(this, new RoutedEventArgs());
    public void ResetCareer() => ResetCareerButton_Click(this, new RoutedEventArgs());

    public void UpdateDriverName(string name)
    {
        _careerService.UpdateDriverName(name);
        RefreshCareerStatus();
        RefreshGraphicalView();
    }

    public bool BuyCar(string carId, bool buyAftermarket)
    {
        _catalogById.TryGetValue(carId, out var installedCar);

        if (_careerService.HasActivePackage && GetPackCarsById().TryGetValue(carId, out var packEntry))
        {
            if (_careerService.TryBuyCareerCar(packEntry, installedCar, buyAftermarket, out var paid, out var error))
            {
                var modeLabel = buyAftermarket ? "Aftermarket" : "New";
                _log.Info($"Purchased {packEntry.DisplayName} ({modeLabel}) for {paid:N0} Cr. Balance: {_careerService.Profile.Credits:N0} Cr.");
                RefreshAllCareerViews(selectCarId: carId);
                return true;
            }

            _log.Error(error);
            return false;
        }

        if (installedCar is not null)
        {
            if (_careerService.TryBuyCar(installedCar, out var error))
            {
                _log.Info($"Purchased {installedCar.DisplayName} for {installedCar.Price:N0} Cr. Balance: {_careerService.Profile.Credits:N0} Cr.");
                RefreshAllCareerViews(selectCarId: carId);
                return true;
            }

            _log.Error(error);
            return false;
        }

        return false;
    }

    public bool SellCar(string carId)
    {
        var owned = _careerService.Profile.OwnedCars.FirstOrDefault(c => string.Equals(c.CarId, carId, StringComparison.OrdinalIgnoreCase));
        if (owned is null)
        {
            return false;
        }

        _catalogById.TryGetValue(carId, out var info);
        var displayName = info?.DisplayName ?? carId;
        var catalogPrice = GetCatalogPriceForCar(carId);
        var sellValue = _careerService.GetSellValue(owned, catalogPrice);

        var confirm = MessageBox.Show(
            this,
            $"Sell {displayName} for {sellValue:N0} Cr?",
            "Sell Car",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
        {
            return false;
        }

        if (_careerService.TrySellCar(carId, catalogPrice, out var refund, out var error))
        {
            _log.Info($"Sold {displayName} for +{refund:N0} Cr. Balance: {_careerService.Profile.Credits:N0} Cr.");
            RefreshAllCareerViews();
            return true;
        }

        _log.Error(error);
        return false;
    }

    public void SetPreferredSkin(string carId, string skinId)
    {
        _careerService.SetPreferredSkin(carId, skinId);
        RefreshGarageGrid(carId);
        RefreshGraphicalView(carId);
    }

    public void AbandonChampionship(string championshipId)
    {
        var champName = _careerService.ActivePackage?.Championships
            .FirstOrDefault(c => string.Equals(c.Definition.Id, championshipId, StringComparison.OrdinalIgnoreCase))
            ?.Definition.Name ?? championshipId;

        var confirm = MessageBox.Show(
            this,
            $"Abandon your current run in '{champName}'? Your race points in this run will be lost.",
            "Abandon Championship",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        _careerService.AbandonChampionship(championshipId);
        _log.Info($"Abandoned championship '{champName}'.");
        RefreshAllCareerViews();
    }

    public async Task LaunchChampionshipRaceAsync(ChampionshipDefinition championship, string carId, string skinId)
    {
        var run = _careerService.StartOrResumeChampionship(championship, carId);
        if (run.NextRaceIndex < 0 || run.NextRaceIndex >= championship.Races.Count)
        {
            _log.Error("No remaining races in this championship.");
            return;
        }

        var race = championship.Races[run.NextRaceIndex];
        var acRoot = AcPathBox.Text.Trim();
        _catalogById.TryGetValue(carId, out var info);
        var skins = info?.AvailableSkins ?? Array.Empty<string>();
        var resolvedSkin = string.IsNullOrWhiteSpace(skinId) ? (skins.FirstOrDefault() ?? string.Empty) : skinId;
        var weatherId = string.IsNullOrWhiteSpace(race.WeatherId)
            ? _pathService.GetDefaultWeatherId(acRoot)
            : race.WeatherId;

        var config = new TestRaceConfig
        {
            CarId = ResolveRaceCarId(carId),
            RecordedCarId = carId,
            SkinId = resolvedSkin,
            TrackId = race.TrackId,
            TrackConfigId = race.TrackConfigId,
            WeatherId = weatherId,
            Laps = Math.Clamp(race.Laps, 1, 99),
            AiCount = Math.Clamp(race.AiCount, 0, 19),
            AiLevel = Math.Clamp(race.AiLevel, 50, 100),
            AiAggression = Math.Clamp(race.AiAggression, 0, 100),
            StartingPosition = Math.Clamp(race.StartingPosition, 1, 1 + Math.Clamp(race.AiCount, 0, 19)),
            DriverName = _careerService.Profile.DriverName,
            SessionName = $"{championship.Name} - {race.Name}",
            SunAngle = TimeOfDayHelper.ToSunAngle(race.TimeOfDay, race.SunAngle),
            TimeMultiplier = race.TimeMultiplier,
            AmbientTempC = race.AmbientTempC,
            RoadTempC = race.RoadTempC,
            WindSpeedMinKmh = race.WindSpeedMinKmh,
            WindSpeedMaxKmh = race.WindSpeedMaxKmh,
            WindDirectionDeg = race.WindDirectionDeg,
            TrackGripPercent = race.TrackGripPercent,
            AvailableSkins = skins,
            AiOpponents = BuildAiOpponents(race, carId, skins)
        };

        await LaunchRaceAsync(
            config,
            isCareerRace: true,
            carDisplayName: info?.DisplayName ?? carId,
            championshipContext: new ChampionshipRaceContext(championship, race));
    }

    public async Task LaunchStandaloneRaceAsync(
        string carId,
        string skinId,
        string trackId,
        string configId,
        string weatherId,
        int laps,
        int aiCount,
        int aiLevel,
        int startPositionMode)
    {
        _catalogById.TryGetValue(carId, out var info);
        var skins = info?.AvailableSkins ?? Array.Empty<string>();
        var resolvedSkin = string.IsNullOrWhiteSpace(skinId) ? (skins.FirstOrDefault() ?? string.Empty) : skinId;
        var totalCars = 1 + aiCount;
        var startingPosition = startPositionMode switch
        {
            0 => 1,
            1 => Math.Max(1, (totalCars + 1) / 2),
            _ => totalCars
        };

        var config = new TestRaceConfig
        {
            CarId = ResolveRaceCarId(carId),
            RecordedCarId = carId,
            SkinId = resolvedSkin,
            TrackId = trackId,
            TrackConfigId = configId,
            WeatherId = weatherId,
            Laps = laps,
            AiCount = aiCount,
            AiLevel = aiLevel,
            StartingPosition = startingPosition,
            DriverName = _careerService.Profile.DriverName,
            SessionName = "Career Race",
            AvailableSkins = skins
        };

        await LaunchRaceAsync(config, isCareerRace: true, carDisplayName: info?.DisplayName ?? carId);
    }

    private void RefreshGraphicalView(string? selectCarId = null)
    {
        var snapshot = new GraphicalStateSnapshot(
            AcRoot: AcPathBox.Text.Trim(),
            HasValidAcRoot: _hasValidAcRoot,
            Package: _careerService.ActivePackage,
            Profile: _careerService.Profile,
            Catalog: _catalog,
            CatalogById: _catalogById,
            TracksByKey: _tracksByKey,
            InstalledTrackKeys: _installedTrackKeys,
            Weathers: _weathers,
            DefaultWeatherId: _defaultWeatherId,
            ImageLoader: _imageLoader,
            CareerService: _careerService,
            EligibilityService: _eligibilityService,
            RewardCalculator: _rewardCalculator);

        GraphicalView.RefreshState(snapshot, selectCarId);
    }
}
