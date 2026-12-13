using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using AcCareerLauncher.Models;
using AcCareerLauncher.Services;
using Microsoft.Win32;

namespace AcCareerLauncher;

public partial class MainWindow : Window
{
    private const string DefaultLayoutLabel = "(default)";
    private const string StartPoleLabel = "P1 (Pole)";
    private const string StartMidLabel = "Mid-Grid";
    private const string StartBackLabel = "Back of Grid";

    private readonly AcPathService _pathService = new();
    private readonly CarCatalogService _catalogService;
    private readonly CareerService _careerService = new();
    private readonly RewardCalculator _rewardCalculator = new();
    private readonly RaceIniWriter _iniWriter = new();
    private readonly GameLauncher _launcher = new();
    private readonly RaceResultReader _resultReader = new();
    private readonly LogService _log = new();
    private AppSettings _settings;
    private CancellationTokenSource? _monitorCts;

    private IReadOnlyList<CarInfo> _catalog = Array.Empty<CarInfo>();
    private Dictionary<string, CarInfo> _catalogById = new(StringComparer.OrdinalIgnoreCase);
    private bool _suppressUiEvents;

    public MainWindow()
    {
        _catalogService = new CarCatalogService(_pathService);

        InitializeComponent();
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

        if (!string.IsNullOrWhiteSpace(_settings.AcRootPath))
        {
            AcPathBox.Text = _settings.AcRootPath;
        }

        RefreshCareerStatus();
        RefreshHistoryGrid();
        UpdateEstimatedPurse();
        ValidateAcPath(log: false);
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

    private void DriverNameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        _careerService.UpdateDriverName(DriverNameBox.Text);
        RefreshCareerStatus();
    }

    private void ResetCareerButton_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            this,
            "Reset your career credits, garage, and race history back to starting defaults?",
            "Reset Career",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        _careerService.Reset();
        if (_catalog.Count > 0)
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

        LoadCareerSkinsForSelectedCar();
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

    private void CareerPrizeInputs_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateEstimatedPurse();
    }

    private void GarageGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var hasSelection = GarageGrid.SelectedItem is GarageCarItem;
        SelectGarageCarButton.IsEnabled = hasSelection;
        SellCarButton.IsEnabled = hasSelection;
    }

    private void SelectGarageCarButton_Click(object sender, RoutedEventArgs e)
    {
        if (GarageGrid.SelectedItem is not GarageCarItem selected)
        {
            return;
        }

        foreach (var item in CareerCarCombo.Items.OfType<GarageCarItem>())
        {
            if (string.Equals(item.CarId, selected.CarId, StringComparison.OrdinalIgnoreCase))
            {
                CareerCarCombo.SelectedItem = item;
                break;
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

        var catalogPrice = _catalogById.TryGetValue(selected.CarId, out var info) ? info.Price : 0;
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

        if (_careerService.TryBuyCar(selected.Car, out var error))
        {
            _log.Info($"Purchased {selected.DisplayName} for {selected.Car.Price:N0} Cr. Balance: {_careerService.Profile.Credits:N0} Cr.");
            RefreshAllCareerViews(selectCarId: selected.Car.CarId);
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
            _catalog = Array.Empty<CarInfo>();
            _catalogById.Clear();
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
        _catalog = _catalogService.LoadCatalog(acRoot);
        _catalogById = _catalog.ToDictionary(c => c.CarId, StringComparer.OrdinalIgnoreCase);

        if (_catalog.Count > 0 && _careerService.EnsureStarterBudget(_catalog.Min(c => c.Price)))
        {
            _log.Info($"Adjusted starting budget to {_careerService.Profile.Credits:N0} Cr to match installed cars.");
        }

        CarCombo.Items.Clear();
        foreach (var car in _pathService.ListCars(acRoot))
        {
            CarCombo.Items.Add(car);
        }

        var tracks = _pathService.ListTracks(acRoot);
        PopulateCombo(TrackCombo, tracks);
        PopulateCombo(CareerTrackCombo, tracks);

        var weathers = _pathService.ListWeathers(acRoot);
        PopulateCombo(CareerWeatherCombo, weathers, preferred: _pathService.GetDefaultWeatherId(acRoot));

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
        RefreshCareerStatus();
        RefreshGarageViews(selectCarId);
        RefreshDealershipGrid();
        RefreshHistoryGrid();
        UpdateCareerLaunchEnabled();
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
        var previousSelectedId = selectCarId ?? (CareerCarCombo.SelectedItem as GarageCarItem)?.CarId;
        var items = BuildGarageItems();

        _suppressUiEvents = true;
        try
        {
            CareerCarCombo.Items.Clear();
            foreach (var item in items)
            {
                CareerCarCombo.Items.Add(item);
            }

            if (items.Count > 0)
            {
                var idx = previousSelectedId is not null
                    ? items.FindIndex(i => string.Equals(i.CarId, previousSelectedId, StringComparison.OrdinalIgnoreCase))
                    : 0;
                CareerCarCombo.SelectedIndex = idx >= 0 ? idx : 0;
            }
        }
        finally
        {
            _suppressUiEvents = false;
        }

        NoOwnedCarsBanner.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        LoadCareerSkinsForSelectedCar();
        RefreshGarageGrid(previousSelectedId);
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
        foreach (var owned in _careerService.Profile.OwnedCars)
        {
            _catalogById.TryGetValue(owned.CarId, out var info);
            var catalogPrice = info?.Price ?? owned.PurchasePrice;
            var sellValue = _careerService.GetSellValue(owned, catalogPrice);

            list.Add(new GarageCarItem
            {
                CarId = owned.CarId,
                DisplayName = info?.DisplayName ?? owned.CarId,
                Brand = info?.Brand ?? string.Empty,
                CarClass = info?.CarClass ?? "-",
                BhpText = info?.BhpText ?? "-",
                PreferredSkinId = owned.PreferredSkinId,
                Races = owned.Races,
                Wins = owned.Wins,
                BestFinishDisplay = owned.BestFinish.HasValue ? $"P{owned.BestFinish.Value}" : "-",
                SellValueDisplay = $"{sellValue:N0} Cr",
                AvailableSkins = info?.AvailableSkins ?? Array.Empty<string>()
            });
        }

        return list;
    }

    private void LoadCareerSkinsForSelectedCar()
    {
        _suppressUiEvents = true;
        try
        {
            CareerSkinCombo.Items.Clear();

            if (CareerCarCombo.SelectedItem is not GarageCarItem selected)
            {
                CareerSkinCombo.IsEnabled = false;
                return;
            }

            if (selected.AvailableSkins.Count == 0)
            {
                CareerSkinCombo.IsEnabled = false;
                return;
            }

            foreach (var skin in selected.AvailableSkins)
            {
                CareerSkinCombo.Items.Add(skin);
            }

            CareerSkinCombo.IsEnabled = true;
            var preferredIdx = selected.AvailableSkins
                .ToList()
                .FindIndex(s => string.Equals(s, selected.PreferredSkinId, StringComparison.OrdinalIgnoreCase));
            CareerSkinCombo.SelectedIndex = preferredIdx >= 0 ? preferredIdx : 0;
        }
        finally
        {
            _suppressUiEvents = false;
        }
    }

    private void RefreshDealershipGrid()
    {
        var query = DealershipSearchBox.Text.Trim();
        var filtered = _catalog.Where(c =>
            string.IsNullOrEmpty(query)
            || c.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
            || c.Brand.Contains(query, StringComparison.OrdinalIgnoreCase)
            || c.CarClass.Contains(query, StringComparison.OrdinalIgnoreCase)
            || c.CarId.Contains(query, StringComparison.OrdinalIgnoreCase));

        var rows = filtered.Select(c => new DealershipRow(c, _careerService.OwnsCar(c.CarId))).ToList();
        DealershipGrid.ItemsSource = rows;
        UpdateDealershipSelectionUi();
    }

    private void UpdateDealershipSelectionUi()
    {
        if (DealershipGrid.SelectedItem is not DealershipRow row)
        {
            BuyCarButton.IsEnabled = false;
            DealershipSelectionText.Text = "Select a car from the catalog to purchase.";
            return;
        }

        if (row.IsOwned)
        {
            BuyCarButton.IsEnabled = false;
            DealershipSelectionText.Text = $"{row.DisplayName} is already in your garage.";
            return;
        }

        var canAfford = _careerService.Profile.Credits >= row.Car.Price;
        BuyCarButton.IsEnabled = canAfford;
        DealershipSelectionText.Text = canAfford
            ? $"Buy {row.DisplayName} for {row.PriceDisplay}."
            : $"Need {row.Car.Price - _careerService.Profile.Credits:N0} more Cr to buy {row.DisplayName}.";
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
            CarId = carItem.CarId,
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

    private async Task LaunchRaceAsync(TestRaceConfig config, bool isCareerRace, string carDisplayName)
    {
        try
        {
            var acRoot = AcPathBox.Text.Trim();
            _iniWriter.Write(config);

            var layoutDisplay = string.IsNullOrEmpty(config.TrackConfigId) ? DefaultLayoutLabel : config.TrackConfigId;
            var modeLabel = isCareerRace ? "Career" : "Test";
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

            await MonitorSessionAsync(process, exeName, lastSnapshot, config, isCareerRace, carDisplayName, ct);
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
                // Brief settle delay in case Assetto Corsa is still flushing race_out.json.
                await Task.Delay(300, ct);
                if (TryLogUpdatedResult(ref lastSnapshot, config, isCareerRace, carDisplayName, ref careerRewardApplied))
                {
                    resultLogged = true;
                    resultDetectedAtUtc ??= DateTime.UtcNow;
                }
            }

            if (process.HasExited)
            {
                await Task.Delay(300, ct);
                if (TryLogUpdatedResult(ref lastSnapshot, config, isCareerRace, carDisplayName, ref careerRewardApplied))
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
                var (breakdown, _) = _careerService.RecordRaceResult(config, carDisplayName, result);
                _log.Info($"Career reward: {breakdown.Summary} (Balance: {_careerService.Profile.Credits:N0} Cr)");
                RefreshAllCareerViews(selectCarId: config.CarId);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            // File may still be written by acs.exe; the next poll tick will retry.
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

    private sealed class GarageCarItem
    {
        public required string CarId { get; init; }
        public required string DisplayName { get; init; }
        public required string Brand { get; init; }
        public required string CarClass { get; init; }
        public required string BhpText { get; init; }
        public required string PreferredSkinId { get; init; }
        public required int Races { get; init; }
        public required int Wins { get; init; }
        public required string BestFinishDisplay { get; init; }
        public required string SellValueDisplay { get; init; }
        public required IReadOnlyList<string> AvailableSkins { get; init; }

        public string DisplayLabel => string.IsNullOrWhiteSpace(Brand) ? DisplayName : $"{DisplayName} ({Brand})";
        public string PreferredSkinDisplay => string.IsNullOrWhiteSpace(PreferredSkinId) ? "(default)" : PreferredSkinId;
    }

    private sealed class DealershipRow
    {
        public DealershipRow(CarInfo car, bool isOwned)
        {
            Car = car;
            IsOwned = isOwned;
        }

        public CarInfo Car { get; }
        public bool IsOwned { get; }
        public string StatusText => IsOwned ? "Owned" : string.Empty;
        public string DisplayName => Car.DisplayName;
        public string Brand => Car.Brand;
        public string CarClass => Car.CarClass;
        public string BhpText => Car.BhpText;
        public string WeightText => Car.WeightText;
        public string PriceDisplay => $"{Car.Price:N0} Cr";
    }

    private sealed class HistoryRow
    {
        public HistoryRow(CareerRaceRecord record)
        {
            DateDisplay = record.CompletedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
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
        public string CarName { get; }
        public string TrackDisplay { get; }
        public string FinishDisplay { get; }
        public int LapsCompleted { get; }
        public string AiDisplay { get; }
        public string BestLapDisplay { get; }
        public string FastestLapDisplay { get; }
        public string RewardDisplay { get; }
    }
}
