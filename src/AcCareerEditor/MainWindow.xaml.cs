using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AcCareerCore.Models;
using AcCareerCore.Services;
using AcCareerEditor.Services;
using Microsoft.Win32;

namespace AcCareerEditor;

public partial class MainWindow : Window
{
    private const string AllFilterLabel = "All";
    private const string NoneLabel = "(none)";

    private readonly AcPathService _pathService = new();
    private readonly AcCatalogService _catalogService;
    private readonly CareerPackageService _packageService = new();
    private readonly RaceEligibilityService _eligibilityService = new();
    private readonly RewardCalculator _rewardCalculator = new();
    private readonly ImageLoaderService _images = new();
    private readonly AppSettings _settings;

    private IReadOnlyList<CarInfo> _installedCars = Array.Empty<CarInfo>();
    private Dictionary<string, CarInfo> _installedCarsById = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<TrackInfo> _installedTracks = Array.Empty<TrackInfo>();
    private IReadOnlyList<string> _weathers = Array.Empty<string>();

    private LoadedCareerPackage? _package;
    private CareerCarEntry? _selectedCareerCar;
    private ChampionshipFileEntry? _selectedChamp;
    private ChampionshipRace? _selectedRace;

    private bool _suppressEvents;
    private bool _isDirty;

    public MainWindow()
    {
        _catalogService = new AcCatalogService(_pathService);
        _settings = AppSettings.Load();

        InitializeComponent();
        InitializeStaticCombos();

        if (!string.IsNullOrWhiteSpace(_settings.AcRootPath))
        {
            AcPathBox.Text = _settings.AcRootPath;
            LoadAcContent(logStatus: false);
        }

        if (!string.IsNullOrWhiteSpace(_settings.LastCareerPath) &&
            File.Exists(Path.Combine(_settings.LastCareerPath, "career.json")))
        {
            OpenCareerFolder(_settings.LastCareerPath);
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_isDirty && _package is not null)
        {
            var res = MessageBox.Show(
                this,
                "You have unsaved changes. Save before closing?",
                "Unsaved Changes",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Warning);

            if (res == MessageBoxResult.Cancel)
            {
                e.Cancel = true;
                return;
            }

            if (res == MessageBoxResult.Yes)
            {
                SaveAll();
            }
        }

        base.OnClosing(e);
    }

    private void InitializeStaticCombos()
    {
        _suppressEvents = true;
        try
        {
            AcCarIncludedFilter.SelectedIndex = 0;
            CareerCarAvailFilter.SelectedIndex = 0;

            CarAvailabilityCombo.ItemsSource = Enum.GetValues<CarAvailability>();
            PrizeCarModeCombo.ItemsSource = Enum.GetValues<PrizeCarMode>();

            RaceTimeCombo.Items.Clear();
            foreach (var preset in TimeOfDayHelper.Presets)
            {
                RaceTimeCombo.Items.Add(preset);
            }
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void MarkDirty(bool dirty = true)
    {
        _isDirty = dirty;
        DirtyBadge.Text = dirty ? "Unsaved changes" : "Saved";
        DirtyBadge.Foreground = dirty
            ? new SolidColorBrush(Color.FromRgb(180, 83, 9))
            : new SolidColorBrush(Color.FromRgb(27, 110, 45));
    }

    #region AC Path & Career Pack Toolbar

    private void BrowseAcButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Select the Assetto Corsa installation folder" };
        if (Directory.Exists(AcPathBox.Text))
        {
            dialog.InitialDirectory = AcPathBox.Text;
        }

        if (dialog.ShowDialog(this) == true)
        {
            AcPathBox.Text = dialog.FolderName;
            LoadAcContent(logStatus: true);
        }
    }

    private void ReloadAcButton_Click(object sender, RoutedEventArgs e)
    {
        LoadAcContent(logStatus: true);
    }

    private void LoadAcContent(bool logStatus)
    {
        var path = AcPathBox.Text.Trim();
        if (!_pathService.IsAcRoot(path))
        {
            _installedCars = Array.Empty<CarInfo>();
            _installedCarsById.Clear();
            _installedTracks = Array.Empty<TrackInfo>();
            _weathers = Array.Empty<string>();
            AcSummaryText.Text = "Invalid AC folder";
            if (logStatus)
            {
                StatusText.Text = $"Invalid Assetto Corsa folder: '{path}'";
            }

            RefreshAllViews();
            return;
        }

        _settings.AcRootPath = path;
        _settings.Save();
        _images.Clear();

        _installedCars = _catalogService.LoadCarCatalog(path);
        _installedCarsById = _installedCars.ToDictionary(c => c.CarId, StringComparer.OrdinalIgnoreCase);
        _installedTracks = _catalogService.LoadTrackCatalog(path);
        _weathers = _pathService.ListWeathers(path);

        AcSummaryText.Text = $"{_installedCars.Count} cars, {_installedTracks.Count} track layouts";
        PopulateAcFilterCombos();
        PopulateTrackAndWeatherCombos();
        RefreshAllViews();

        if (logStatus)
        {
            StatusText.Text = $"Loaded AC content: {_installedCars.Count} cars, {_installedTracks.Count} track layouts, {_weathers.Count} weather presets.";
        }
    }

    private void PopulateAcFilterCombos()
    {
        _suppressEvents = true;
        try
        {
            var countries = _installedCars
                .Select(c => c.Country)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var brands = _installedCars
                .Select(c => c.Brand)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var classes = _installedCars
                .Select(c => c.CarClass)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                .ToList();

            FillComboWithAll(AcCarCountryFilter, countries);
            FillComboWithAll(AcCarClassFilter, classes);

            FillQuickPick(CondCountryQuickPick, "+ Country", countries);
            FillQuickPick(CondBrandQuickPick, "+ Brand", brands);
            FillQuickPick(CondClassQuickPick, "+ Class", classes);
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private static void FillComboWithAll(ComboBox combo, IEnumerable<string> values)
    {
        combo.Items.Clear();
        combo.Items.Add(AllFilterLabel);
        foreach (var v in values)
        {
            combo.Items.Add(v);
        }

        combo.SelectedIndex = 0;
    }

    private static void FillQuickPick(ComboBox combo, string placeholder, IEnumerable<string> values)
    {
        combo.Items.Clear();
        combo.Items.Add(placeholder);
        foreach (var v in values)
        {
            combo.Items.Add(v);
        }

        combo.SelectedIndex = 0;
    }

    private void PopulateTrackAndWeatherCombos()
    {
        _suppressEvents = true;
        try
        {
            var trackItems = _installedTracks
                .Select(t => new TrackOption(t))
                .ToList();
            RaceTrackCombo.ItemsSource = trackItems;

            RaceWeatherCombo.Items.Clear();
            foreach (var w in _weathers)
            {
                RaceWeatherCombo.Items.Add(w);
            }
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void NewCareerButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscardIfDirty())
        {
            return;
        }

        var folderDialog = new OpenFolderDialog { Title = "Select an empty folder for the new career pack" };
        if (folderDialog.ShowDialog(this) != true)
        {
            return;
        }

        var nameDialog = new InputDialog("New Career", "Enter a name for the career:", "Gran Turismo Style Career")
        {
            Owner = this
        };
        if (nameDialog.ShowDialog() != true || string.IsNullOrWhiteSpace(nameDialog.InputValue))
        {
            return;
        }

        try
        {
            _package = _packageService.CreateNew(folderDialog.FolderName, nameDialog.InputValue.Trim());
            _settings.LastCareerPath = folderDialog.FolderName;
            _settings.Save();

            OnPackageLoaded();
            MarkDirty(false);
            StatusText.Text = $"Created new career '{_package.Manifest.Name}' in {_package.FolderPath}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Failed to create career", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenCareerButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscardIfDirty())
        {
            return;
        }

        var dialog = new OpenFolderDialog { Title = "Select a career folder containing career.json" };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        OpenCareerFolder(dialog.FolderName);
    }

    private void OpenCareerFolder(string folderPath)
    {
        try
        {
            _package = _packageService.Load(folderPath);
            _settings.LastCareerPath = folderPath;
            _settings.Save();

            OnPackageLoaded();
            MarkDirty(false);
            StatusText.Text = $"Opened career '{_package.Manifest.Name}' ({_package.CarList.Cars.Count} cars, {_package.Championships.Count} championships).";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Failed to open career", MessageBoxButton.OK, MessageBoxImage.Error);
            StatusText.Text = $"Error opening career: {ex.Message}";
        }
    }

    private void OnPackageLoaded()
    {
        CareerPathBox.Text = _package?.FolderPath ?? string.Empty;
        EditorTabs.IsEnabled = _package is not null;
        SaveAllButton.IsEnabled = _package is not null;
        ValidateButton.IsEnabled = _package is not null;
        OpenFolderButton.IsEnabled = _package is not null;

        _selectedCareerCar = null;
        _selectedChamp = _package?.Championships.FirstOrDefault();
        _selectedRace = _selectedChamp?.Definition.Races.FirstOrDefault();

        RefreshAllViews();
        RunValidation(showPopup: false);
    }

    private void SaveAllButton_Click(object sender, RoutedEventArgs e)
    {
        SaveAll();
    }

    private void SaveAll()
    {
        if (_package is null)
        {
            return;
        }

        try
        {
            _packageService.SaveAll(_package);
            MarkDirty(false);
            RunValidation(showPopup: false);
            StatusText.Text = $"Saved career '{_package.Manifest.Name}' to {_package.FolderPath}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Save Failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ValidateButton_Click(object sender, RoutedEventArgs e)
    {
        RunValidation(showPopup: true);
    }

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
    {
        if (_package is null || !Directory.Exists(_package.FolderPath))
        {
            return;
        }

        Process.Start(new ProcessStartInfo("explorer.exe", _package.FolderPath) { UseShellExecute = true });
    }

    private bool ConfirmDiscardIfDirty()
    {
        if (!_isDirty || _package is null)
        {
            return true;
        }

        var res = MessageBox.Show(
            this,
            "Save changes to the current career first?",
            "Unsaved Changes",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Warning);

        if (res == MessageBoxResult.Cancel) return false;
        if (res == MessageBoxResult.Yes) SaveAll();
        return true;
    }

    #endregion

    #region Refresh All & Career Manifest Tab

    private void RefreshAllViews()
    {
        RefreshManifestView();
        RefreshSummary();
        RefreshAcCarGallery();
        RefreshCareerCarsGrid();
        RefreshChampionshipList();
        RefreshChampionshipEditor();
    }

    private void RefreshManifestView()
    {
        _suppressEvents = true;
        try
        {
            if (_package is null)
            {
                return;
            }

            var m = _package.Manifest;
            CareerIdBox.Text = m.Id;
            CareerNameBox.Text = m.Name;
            CareerAuthorBox.Text = m.Author;
            CareerVersionBox.Text = m.Version;
            CareerStartingCreditsBox.Text = m.StartingCredits.ToString(CultureInfo.InvariantCulture);
            CarsFileBox.Text = m.CarsFile;
            SaveFileBox.Text = m.SaveFile;
            CareerDescriptionBox.Text = m.Description;

            RefreshStarterCarCombo();
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void RefreshStarterCarCombo()
    {
        if (_package is null)
        {
            return;
        }

        var options = new List<StarterCarOption> { new(null, NoneLabel) };
        foreach (var car in _package.CarList.Cars.OrderBy(c => c.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            var label = string.IsNullOrWhiteSpace(car.DisplayName) ? car.CarId : $"{car.DisplayName} ({car.CarId})";
            options.Add(new StarterCarOption(car.CarId, label));
        }

        StarterCarCombo.ItemsSource = options;
        var selected = options.FirstOrDefault(o =>
            string.Equals(o.CarId, _package.Manifest.StarterCarId, StringComparison.OrdinalIgnoreCase)) ?? options[0];
        StarterCarCombo.SelectedItem = selected;
    }

    private void ManifestField_Changed(object sender, TextChangedEventArgs e)
    {
        if (_suppressEvents || _package is null)
        {
            return;
        }

        var m = _package.Manifest;
        m.Id = CareerIdBox.Text.Trim();
        m.Name = CareerNameBox.Text.Trim();
        m.Author = CareerAuthorBox.Text.Trim();
        m.Version = CareerVersionBox.Text.Trim();
        if (int.TryParse(CareerStartingCreditsBox.Text.Trim(), out var credits) && credits >= 0)
        {
            m.StartingCredits = credits;
        }

        if (!string.IsNullOrWhiteSpace(CarsFileBox.Text))
        {
            m.CarsFile = CarsFileBox.Text.Trim();
        }

        if (!string.IsNullOrWhiteSpace(SaveFileBox.Text))
        {
            m.SaveFile = SaveFileBox.Text.Trim();
        }

        m.Description = CareerDescriptionBox.Text;
        MarkDirty();
    }

    private void StarterCarCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || _package is null || StarterCarCombo.SelectedItem is not StarterCarOption option)
        {
            return;
        }

        _package.Manifest.StarterCarId = option.CarId;
        MarkDirty();
    }

    private void RefreshSummary()
    {
        if (_package is null)
        {
            return;
        }

        var cars = _package.CarList.Cars;
        var newOnly = cars.Count(c => c.Availability == CarAvailability.NewOnly);
        var usedOnly = cars.Count(c => c.Availability == CarAvailability.AftermarketOnly);
        var both = cars.Count(c => c.Availability == CarAvailability.NewAndAftermarket);
        var prizeOnly = cars.Count(c => c.Availability == CarAvailability.PrizeOnly);
        var missing = _installedCars.Count > 0
            ? cars.Count(c => !_installedCarsById.ContainsKey(c.CarId))
            : 0;

        SummaryCarsText.Text = $"Cars in career: {cars.Count}";
        SummaryAvailabilityText.Text = $"New: {newOnly} | Aftermarket: {usedOnly} | Both: {both} | Prize Only: {prizeOnly}";
        SummaryMissingCarsText.Text = _installedCars.Count > 0
            ? $"Not installed in AC: {missing}"
            : "Load an AC folder to check installed cars/tracks.";
        SummaryChampsText.Text = $"Championships: {_package.Championships.Count}";
        SummaryRacesText.Text = $"Total races: {_package.Championships.Sum(c => c.Definition.Races.Count)}";
    }

    private void RunValidation(bool showPopup)
    {
        if (_package is null)
        {
            return;
        }

        var installedCarIds = _installedCars.Count > 0
            ? new HashSet<string>(_installedCars.Select(c => c.CarId), StringComparer.OrdinalIgnoreCase)
            : null;
        var installedTrackKeys = _installedTracks.Count > 0
            ? new HashSet<string>(_installedTracks.Select(t => t.Key), StringComparer.OrdinalIgnoreCase)
            : null;

        var issues = CareerPackageService.Validate(_package, installedCarIds, installedTrackKeys);
        ValidationList.Items.Clear();

        if (issues.Count == 0)
        {
            ValidationList.Items.Add("OK — No issues found.");
        }
        else
        {
            foreach (var issue in issues)
            {
                ValidationList.Items.Add(issue);
            }
        }

        if (showPopup)
        {
            var msg = issues.Count == 0
                ? "Validation passed with no issues!"
                : $"Found {issues.Count} issue(s):\n\n" + string.Join("\n", issues.Take(15));
            MessageBox.Show(
                this,
                msg,
                "Validation Result",
                MessageBoxButton.OK,
                issues.Count == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
    }

    #endregion

    #region Cars Tab (Photo Browser + Career Car Editor)

    private void AcCarFilter_Changed(object sender, EventArgs e)
    {
        if (_suppressEvents)
        {
            return;
        }

        RefreshAcCarGallery();
    }

    private List<CarInfo> GetFilteredInstalledCars()
    {
        var query = AcCarSearchBox.Text.Trim();
        var country = AcCarCountryFilter.SelectedItem as string ?? AllFilterLabel;
        var carClass = AcCarClassFilter.SelectedItem as string ?? AllFilterLabel;
        var includedMode = (AcCarIncludedFilter.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? AllFilterLabel;
        var careerIds = _package?.CarList.Cars
            .Select(c => c.CarId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        return _installedCars.Where(c =>
        {
            var inCareer = careerIds.Contains(c.CarId);
            if (includedMode == "In Career" && !inCareer) return false;
            if (includedMode == "Not Included" && inCareer) return false;
            if (country != AllFilterLabel && !string.Equals(c.Country, country, StringComparison.OrdinalIgnoreCase)) return false;
            if (carClass != AllFilterLabel && !string.Equals(c.CarClass, carClass, StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.IsNullOrEmpty(query)
                && !c.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !c.Brand.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !c.CarId.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !c.Country.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return true;
        }).ToList();
    }

    private void RefreshAcCarGallery()
    {
        if (AcCarGallery is null)
        {
            return;
        }

        var careerIds = _package?.CarList.Cars
            .Select(c => c.CarId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var filtered = GetFilteredInstalledCars();
        var cards = filtered.Select(c => new AcCarCardItem(
            c,
            isIncluded: careerIds.Contains(c.CarId),
            thumbnail: _images.LoadThumbnail(c.PreviewImagePath, 240)))
            .ToList();

        AcCarGallery.ItemsSource = cards;
        AcGalleryCountText.Text = $"{cards.Count} car(s) shown";
    }

    private void AcCarIncludeCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_package is null || sender is not CheckBox { Tag: AcCarCardItem card })
        {
            return;
        }

        var shouldInclude = card.IsIncluded;
        SetCarIncluded(card.Info, shouldInclude);
        card.RefreshVisual();
        RefreshCareerCarsGrid(selectCarId: shouldInclude ? card.Info.CarId : null);
        RefreshSummary();
        RefreshStarterCarCombo();
        RefreshEligibleCarsPreview();
        MarkDirty();
    }

    private void SetCarIncluded(CarInfo info, bool include)
    {
        if (_package is null)
        {
            return;
        }

        var existing = _package.CarList.Cars.FirstOrDefault(c =>
            string.Equals(c.CarId, info.CarId, StringComparison.OrdinalIgnoreCase));

        if (include && existing is null)
        {
            _package.CarList.Cars.Add(AcCatalogService.CreateCareerCarEntry(info));
        }
        else if (!include && existing is not null)
        {
            _package.CarList.Cars.Remove(existing);
            if (ReferenceEquals(_selectedCareerCar, existing))
            {
                _selectedCareerCar = null;
            }
        }
    }

    private void AddAllFilteredCars_Click(object sender, RoutedEventArgs e)
    {
        if (_package is null)
        {
            return;
        }

        var filtered = GetFilteredInstalledCars();
        foreach (var info in filtered)
        {
            SetCarIncluded(info, include: true);
        }

        RefreshAcCarGallery();
        RefreshCareerCarsGrid();
        RefreshSummary();
        RefreshStarterCarCombo();
        RefreshEligibleCarsPreview();
        MarkDirty();
        StatusText.Text = $"Added {filtered.Count} filtered car(s) to career list.";
    }

    private void RemoveAllFilteredCars_Click(object sender, RoutedEventArgs e)
    {
        if (_package is null)
        {
            return;
        }

        var filtered = GetFilteredInstalledCars();
        foreach (var info in filtered)
        {
            SetCarIncluded(info, include: false);
        }

        RefreshAcCarGallery();
        RefreshCareerCarsGrid();
        RefreshSummary();
        RefreshStarterCarCombo();
        RefreshEligibleCarsPreview();
        MarkDirty();
        StatusText.Text = $"Removed filtered car(s) from career list.";
    }

    private void CareerCarFilter_Changed(object sender, EventArgs e)
    {
        if (_suppressEvents)
        {
            return;
        }

        RefreshCareerCarsGrid(_selectedCareerCar?.CarId);
    }

    private void RefreshCareerCarsGrid(string? selectCarId = null)
    {
        if (_package is null || CareerCarsGrid is null)
        {
            return;
        }

        var query = CareerCarSearchBox.Text.Trim();
        var availFilter = (CareerCarAvailFilter.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? AllFilterLabel;

        var rows = _package.CarList.Cars
            .Where(c =>
            {
                var installed = _installedCarsById.ContainsKey(c.CarId);
                if (availFilter == "Not Installed" && installed) return false;
                if (availFilter != AllFilterLabel && availFilter != "Not Installed"
                    && !string.Equals(c.Availability.ToString(), availFilter, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                if (!string.IsNullOrEmpty(query)
                    && !c.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
                    && !c.Brand.Contains(query, StringComparison.OrdinalIgnoreCase)
                    && !c.CarId.Contains(query, StringComparison.OrdinalIgnoreCase)
                    && !c.Country.Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                return true;
            })
            .OrderBy(c => c.Price)
            .ThenBy(c => c.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(c =>
            {
                _installedCarsById.TryGetValue(c.CarId, out var info);
                return new CareerCarRow(
                    c,
                    isInstalled: _installedCars.Count == 0 || info is not null,
                    thumbnail: _images.LoadThumbnail(info?.PreviewImagePath, 120));
            })
            .ToList();

        _suppressEvents = true;
        try
        {
            CareerCarsGrid.ItemsSource = rows;
            var targetId = selectCarId ?? _selectedCareerCar?.CarId;
            if (!string.IsNullOrEmpty(targetId))
            {
                var match = rows.FirstOrDefault(r =>
                    string.Equals(r.Entry.CarId, targetId, StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                {
                    CareerCarsGrid.SelectedItem = match;
                    _selectedCareerCar = match.Entry;
                }
            }
        }
        finally
        {
            _suppressEvents = false;
        }

        LoadSelectedCarEditor();
    }

    private void CareerCarsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents)
        {
            return;
        }

        _selectedCareerCar = (CareerCarsGrid.SelectedItem as CareerCarRow)?.Entry;
        LoadSelectedCarEditor();
    }

    private void LoadSelectedCarEditor()
    {
        _suppressEvents = true;
        try
        {
            if (_selectedCareerCar is null)
            {
                CarEditPanel.IsEnabled = false;
                SelectedCarPhoto.Source = null;
                SelectedCarTitle.Text = "Select a car";
                SelectedCarIdText.Text = string.Empty;
                SelectedCarInstalledText.Text = string.Empty;
                EffectiveAftermarketText.Text = string.Empty;
                return;
            }

            CarEditPanel.IsEnabled = true;
            var c = _selectedCareerCar;
            _installedCarsById.TryGetValue(c.CarId, out var info);

            SelectedCarPhoto.Source = _images.LoadThumbnail(info?.PreviewImagePath, 300);
            SelectedCarTitle.Text = string.IsNullOrWhiteSpace(c.DisplayName) ? c.CarId : c.DisplayName;
            SelectedCarIdText.Text = c.CarId;
            if (_installedCars.Count == 0)
            {
                SelectedCarInstalledText.Text = "Load AC folder to check install status";
                SelectedCarInstalledText.Foreground = Brushes.Gray;
            }
            else if (info is not null)
            {
                SelectedCarInstalledText.Text = "Installed in Assetto Corsa";
                SelectedCarInstalledText.Foreground = new SolidColorBrush(Color.FromRgb(27, 110, 45));
            }
            else
            {
                SelectedCarInstalledText.Text = "NOT INSTALLED in your Assetto Corsa folder";
                SelectedCarInstalledText.Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28));
            }

            CarPriceBox.Text = c.Price.ToString(CultureInfo.InvariantCulture);
            CarAftermarketPriceBox.Text = c.AftermarketPrice?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            CarAvailabilityCombo.SelectedItem = c.Availability;
            CarDisplayNameBox.Text = c.DisplayName;
            CarBrandBox.Text = c.Brand;
            CarCountryBox.Text = c.Country;
            CarClassBox.Text = c.CarClass;
            CarBhpBox.Text = c.Bhp?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            CarWeightBox.Text = c.WeightKg?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            CarYearBox.Text = c.Year?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            CarDrivetrainBox.Text = c.Drivetrain;
            CarTagsBox.Text = string.Join(", ", c.Tags);
            CarNotesBox.Text = c.Notes;

            UpdateEffectiveAftermarketLabel();
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void CarEditField_Changed(object sender, EventArgs e)
    {
        if (_suppressEvents || _selectedCareerCar is null)
        {
            return;
        }

        var c = _selectedCareerCar;
        if (int.TryParse(CarPriceBox.Text.Trim(), out var price) && price >= 0)
        {
            c.Price = price;
        }

        c.AftermarketPrice = ParseOptionalInt(CarAftermarketPriceBox.Text);
        if (CarAvailabilityCombo.SelectedItem is CarAvailability avail)
        {
            c.Availability = avail;
        }

        c.DisplayName = CarDisplayNameBox.Text.Trim();
        c.Brand = CarBrandBox.Text.Trim();
        c.Country = CarCountryBox.Text.Trim();
        c.CarClass = CarClassBox.Text.Trim();
        c.Bhp = ParseOptionalInt(CarBhpBox.Text);
        c.WeightKg = ParseOptionalInt(CarWeightBox.Text);
        c.Year = ParseOptionalInt(CarYearBox.Text);
        c.Drivetrain = CarDrivetrainBox.Text.Trim().ToUpperInvariant();
        c.Tags = SplitCsv(CarTagsBox.Text);
        c.Notes = CarNotesBox.Text.Trim();

        UpdateEffectiveAftermarketLabel();
        CareerCarsGrid.Items.Refresh();
        RefreshSummary();
        RefreshEligibleCarsPreview();
        MarkDirty();
    }

    private void UpdateEffectiveAftermarketLabel()
    {
        if (_selectedCareerCar is null)
        {
            EffectiveAftermarketText.Text = string.Empty;
            return;
        }

        EffectiveAftermarketText.Text = _selectedCareerCar.Availability switch
        {
            CarAvailability.PrizeOnly => "Prize Car Only (not for sale)",
            CarAvailability.NewOnly => $"New Dealership: {_selectedCareerCar.Price:N0} Cr",
            _ => $"Aftermarket Price: {_selectedCareerCar.EffectiveAftermarketPrice:N0} Cr"
        };
    }

    private void AutoPriceCarButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedCareerCar is null)
        {
            return;
        }

        var bhpText = _selectedCareerCar.Bhp.HasValue ? $"{_selectedCareerCar.Bhp.Value} bhp" : string.Empty;
        _selectedCareerCar.Price = AcCatalogService.EstimatePrice(_selectedCareerCar.CarId, _selectedCareerCar.CarClass, bhpText);
        _selectedCareerCar.AftermarketPrice = null;
        LoadSelectedCarEditor();
        CareerCarsGrid.Items.Refresh();
        MarkDirty();
    }

    private void SyncCarFromAcButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedCareerCar is null || !_installedCarsById.TryGetValue(_selectedCareerCar.CarId, out var info))
        {
            StatusText.Text = "Car is not installed in the loaded Assetto Corsa folder.";
            return;
        }

        _selectedCareerCar.DisplayName = info.DisplayName;
        _selectedCareerCar.Brand = info.Brand;
        _selectedCareerCar.Country = info.Country;
        _selectedCareerCar.CarClass = info.CarClass;
        _selectedCareerCar.Drivetrain = info.Drivetrain;
        _selectedCareerCar.Bhp = info.Bhp;
        _selectedCareerCar.WeightKg = info.WeightKg;
        _selectedCareerCar.Year = info.Year;
        _selectedCareerCar.Tags = info.Tags.ToList();
        LoadSelectedCarEditor();
        CareerCarsGrid.Items.Refresh();
        RefreshEligibleCarsPreview();
        MarkDirty();
    }

    private void RemoveSelectedCareerCar_Click(object sender, RoutedEventArgs e)
    {
        if (_package is null || _selectedCareerCar is null)
        {
            return;
        }

        _package.CarList.Cars.Remove(_selectedCareerCar);
        _selectedCareerCar = null;
        RefreshAcCarGallery();
        RefreshCareerCarsGrid();
        RefreshSummary();
        RefreshStarterCarCombo();
        RefreshEligibleCarsPreview();
        MarkDirty();
    }

    #endregion

    #region Championships Tab

    private void RefreshChampionshipList()
    {
        if (_package is null || ChampionshipList is null)
        {
            return;
        }

        var items = _package.Championships
            .Select(c => new ChampListItem(c))
            .ToList();

        _suppressEvents = true;
        try
        {
            ChampionshipList.ItemsSource = items;
            if (_selectedChamp is not null)
            {
                var match = items.FirstOrDefault(i => ReferenceEquals(i.Entry, _selectedChamp));
                ChampionshipList.SelectedItem = match;
            }
            else if (items.Count > 0)
            {
                ChampionshipList.SelectedIndex = 0;
                _selectedChamp = items[0].Entry;
            }
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void ChampionshipList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents)
        {
            return;
        }

        _selectedChamp = (ChampionshipList.SelectedItem as ChampListItem)?.Entry;
        _selectedRace = _selectedChamp?.Definition.Races.FirstOrDefault();
        RefreshChampionshipEditor();
    }

    private void AddChampionship_Click(object sender, RoutedEventArgs e)
    {
        if (_package is null)
        {
            return;
        }

        var dialog = new InputDialog("New Championship", "Championship name:", "British Championship") { Owner = this };
        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.InputValue))
        {
            return;
        }

        _selectedChamp = _packageService.AddChampionship(_package, dialog.InputValue.Trim());
        _selectedRace = null;
        RefreshChampionshipList();
        RefreshChampionshipEditor();
        RefreshSummary();
        MarkDirty();
    }

    private void DuplicateChampionship_Click(object sender, RoutedEventArgs e)
    {
        if (_package is null || _selectedChamp is null)
        {
            return;
        }

        var copyJson = System.Text.Json.JsonSerializer.Serialize(_selectedChamp.Definition, CareerPackageService.JsonOptions);
        var copyDef = System.Text.Json.JsonSerializer.Deserialize<ChampionshipDefinition>(copyJson, CareerPackageService.JsonOptions)!;
        var entry = _packageService.AddChampionship(_package, $"{_selectedChamp.Definition.Name} Copy");
        copyDef.Id = entry.Definition.Id;
        copyDef.Name = entry.Definition.Name;
        entry.Definition = copyDef;
        _selectedChamp = entry;
        _selectedRace = entry.Definition.Races.FirstOrDefault();

        RefreshChampionshipList();
        RefreshChampionshipEditor();
        RefreshSummary();
        MarkDirty();
    }

    private void DeleteChampionship_Click(object sender, RoutedEventArgs e)
    {
        if (_package is null || _selectedChamp is null)
        {
            return;
        }

        var res = MessageBox.Show(
            this,
            $"Delete championship '{_selectedChamp.Definition.Name}' and its file '{_selectedChamp.RelativePath}'?",
            "Delete Championship",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (res != MessageBoxResult.Yes)
        {
            return;
        }

        _packageService.RemoveChampionship(_package, _selectedChamp, deleteFile: true);
        _selectedChamp = _package.Championships.FirstOrDefault();
        _selectedRace = _selectedChamp?.Definition.Races.FirstOrDefault();
        RefreshChampionshipList();
        RefreshChampionshipEditor();
        RefreshSummary();
        MarkDirty();
    }

    private void MoveChampUp_Click(object sender, RoutedEventArgs e)
    {
        if (_package is null || _selectedChamp is null) return;
        var idx = _package.Championships.IndexOf(_selectedChamp);
        if (idx <= 0) return;
        (_package.Championships[idx - 1], _package.Championships[idx]) = (_package.Championships[idx], _package.Championships[idx - 1]);
        RefreshChampionshipList();
        MarkDirty();
    }

    private void MoveChampDown_Click(object sender, RoutedEventArgs e)
    {
        if (_package is null || _selectedChamp is null) return;
        var idx = _package.Championships.IndexOf(_selectedChamp);
        if (idx < 0 || idx >= _package.Championships.Count - 1) return;
        (_package.Championships[idx + 1], _package.Championships[idx]) = (_package.Championships[idx], _package.Championships[idx + 1]);
        RefreshChampionshipList();
        MarkDirty();
    }

    private void RefreshChampionshipEditor()
    {
        _suppressEvents = true;
        try
        {
            if (_selectedChamp is null)
            {
                ChampSubTabs.IsEnabled = false;
                ChampFilePathText.Text = string.Empty;
                return;
            }

            ChampSubTabs.IsEnabled = true;
            ChampFilePathText.Text = _selectedChamp.RelativePath;
            var d = _selectedChamp.Definition;

            ChampIdBox.Text = d.Id;
            ChampNameBox.Text = d.Name;
            ChampCategoryBox.Text = d.Category;
            ChampDifficultyBox.Text = d.Difficulty.ToString(CultureInfo.InvariantCulture);
            ChampDescriptionBox.Text = d.Description;

            var cond = d.EntryConditions;
            CondCountriesBox.Text = string.Join(", ", cond.AllowedCountries);
            CondBrandsBox.Text = string.Join(", ", cond.AllowedBrands);
            CondClassesBox.Text = string.Join(", ", cond.AllowedClasses);
            CondDrivetrainsBox.Text = string.Join(", ", cond.AllowedDrivetrains);
            CondTagsBox.Text = string.Join(", ", cond.RequiredTags);
            CondAllowedCarsBox.Text = string.Join(", ", cond.AllowedCarIds);
            CondExcludedCarsBox.Text = string.Join(", ", cond.ExcludedCarIds);
            CondMinBhpBox.Text = cond.MinBhp?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            CondMaxBhpBox.Text = cond.MaxBhp?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            CondMinWeightBox.Text = cond.MinWeightKg?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            CondMaxWeightBox.Text = cond.MaxWeightKg?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            CondMinYearBox.Text = cond.MinYear?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            CondMaxYearBox.Text = cond.MaxYear?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

            ChampBonus1Box.Text = d.PrizeMoney.First.ToString(CultureInfo.InvariantCulture);
            ChampBonus2Box.Text = d.PrizeMoney.Second.ToString(CultureInfo.InvariantCulture);
            ChampBonus3Box.Text = d.PrizeMoney.Third.ToString(CultureInfo.InvariantCulture);
            PrizeCarModeCombo.SelectedItem = d.PrizeCar.Mode;
            PrizeCarMinPosBox.Text = d.PrizeCar.MinPosition.ToString(CultureInfo.InvariantCulture);
            PrizeCarAllowDupCheck.IsChecked = d.PrizeCar.AllowDuplicate;

            RefreshPrizeCarList();
            RefreshEligibleCarsPreview();
            RefreshRaceList();
            RefreshRaceEditor();
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void ChampField_Changed(object sender, TextChangedEventArgs e)
    {
        if (_suppressEvents || _selectedChamp is null) return;
        var d = _selectedChamp.Definition;
        d.Id = ChampIdBox.Text.Trim();
        d.Name = ChampNameBox.Text.Trim();
        d.Category = ChampCategoryBox.Text.Trim();
        if (int.TryParse(ChampDifficultyBox.Text.Trim(), out var diff))
        {
            d.Difficulty = Math.Clamp(diff, 1, 5);
        }

        d.Description = ChampDescriptionBox.Text;
        ChampionshipList.Items.Refresh();
        MarkDirty();
    }

    private void ChampCondition_Changed(object sender, TextChangedEventArgs e)
    {
        if (_suppressEvents || _selectedChamp is null) return;
        var c = _selectedChamp.Definition.EntryConditions;
        c.AllowedCountries = SplitCsv(CondCountriesBox.Text);
        c.AllowedBrands = SplitCsv(CondBrandsBox.Text);
        c.AllowedClasses = SplitCsv(CondClassesBox.Text);
        c.AllowedDrivetrains = SplitCsv(CondDrivetrainsBox.Text);
        c.RequiredTags = SplitCsv(CondTagsBox.Text);
        c.AllowedCarIds = SplitCsv(CondAllowedCarsBox.Text);
        c.ExcludedCarIds = SplitCsv(CondExcludedCarsBox.Text);
        c.MinBhp = ParseOptionalInt(CondMinBhpBox.Text);
        c.MaxBhp = ParseOptionalInt(CondMaxBhpBox.Text);
        c.MinWeightKg = ParseOptionalInt(CondMinWeightBox.Text);
        c.MaxWeightKg = ParseOptionalInt(CondMaxWeightBox.Text);
        c.MinYear = ParseOptionalInt(CondMinYearBox.Text);
        c.MaxYear = ParseOptionalInt(CondMaxYearBox.Text);

        RefreshEligibleCarsPreview();
        MarkDirty();
    }

    private void CondCountryQuickPick_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        AppendFromQuickPick(CondCountryQuickPick, CondCountriesBox);
    }

    private void CondBrandQuickPick_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        AppendFromQuickPick(CondBrandQuickPick, CondBrandsBox);
    }

    private void CondClassQuickPick_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        AppendFromQuickPick(CondClassQuickPick, CondClassesBox);
    }

    private void AppendFromQuickPick(ComboBox combo, TextBox targetBox)
    {
        if (_suppressEvents || combo.SelectedIndex <= 0 || combo.SelectedItem is not string val)
        {
            return;
        }

        var items = SplitCsv(targetBox.Text);
        if (!items.Contains(val, StringComparer.OrdinalIgnoreCase))
        {
            items.Add(val);
            targetBox.Text = string.Join(", ", items);
        }

        _suppressEvents = true;
        combo.SelectedIndex = 0;
        _suppressEvents = false;
    }

    private void PickAllowedCars_Click(object sender, RoutedEventArgs e)
    {
        var picked = ShowCarPicker("Select Allowed Cars");
        if (picked.Count == 0) return;
        var merged = SplitCsv(CondAllowedCarsBox.Text).Union(picked, StringComparer.OrdinalIgnoreCase).ToList();
        CondAllowedCarsBox.Text = string.Join(", ", merged);
    }

    private void PickExcludedCars_Click(object sender, RoutedEventArgs e)
    {
        var picked = ShowCarPicker("Select Excluded Cars");
        if (picked.Count == 0) return;
        var merged = SplitCsv(CondExcludedCarsBox.Text).Union(picked, StringComparer.OrdinalIgnoreCase).ToList();
        CondExcludedCarsBox.Text = string.Join(", ", merged);
    }

    private void RefreshEligibleCarsPreview()
    {
        if (_package is null || _selectedChamp is null || EligibleCountText is null)
        {
            return;
        }

        var conditions = _selectedChamp.Definition.EntryConditions;
        var matches = new List<string>();
        foreach (var car in _package.CarList.Cars)
        {
            _installedCarsById.TryGetValue(car.CarId, out var info);
            if (_eligibilityService.Check(car.CarId, conditions, car, info).IsEligible)
            {
                matches.Add(string.IsNullOrWhiteSpace(car.DisplayName) ? car.CarId : car.DisplayName);
            }
        }

        EligibleCountText.Text = $"Eligible career cars: {matches.Count} / {_package.CarList.Cars.Count}";
        EligiblePreviewText.Text = matches.Count == 0
            ? "No cars in cars.json match these conditions yet."
            : string.Join(", ", matches.Take(20)) + (matches.Count > 20 ? $" ... (+{matches.Count - 20} more)" : string.Empty);
    }

    private void ChampRewardField_Changed(object sender, EventArgs e)
    {
        if (_suppressEvents || _selectedChamp is null) return;
        var d = _selectedChamp.Definition;
        if (int.TryParse(ChampBonus1Box.Text.Trim(), out var b1) && b1 >= 0) d.PrizeMoney.First = b1;
        if (int.TryParse(ChampBonus2Box.Text.Trim(), out var b2) && b2 >= 0) d.PrizeMoney.Second = b2;
        if (int.TryParse(ChampBonus3Box.Text.Trim(), out var b3) && b3 >= 0) d.PrizeMoney.Third = b3;
        if (PrizeCarModeCombo.SelectedItem is PrizeCarMode mode) d.PrizeCar.Mode = mode;
        if (int.TryParse(PrizeCarMinPosBox.Text.Trim(), out var minPos) && minPos >= 1) d.PrizeCar.MinPosition = minPos;
        d.PrizeCar.AllowDuplicate = PrizeCarAllowDupCheck.IsChecked == true;
        MarkDirty();
    }

    private void RefreshPrizeCarList()
    {
        if (_selectedChamp is null)
        {
            PrizeCarList.ItemsSource = null;
            return;
        }

        PrizeCarList.ItemsSource = BuildCarDisplayItems(_selectedChamp.Definition.PrizeCar.CarIds);
    }

    private void AddPrizeCar_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedChamp is null) return;
        var picked = ShowCarPicker("Select Prize Car(s)");
        if (picked.Count == 0) return;

        foreach (var id in picked)
        {
            if (!_selectedChamp.Definition.PrizeCar.CarIds.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                _selectedChamp.Definition.PrizeCar.CarIds.Add(id);
            }
        }

        if (_selectedChamp.Definition.PrizeCar.Mode == PrizeCarMode.None)
        {
            _selectedChamp.Definition.PrizeCar.Mode = _selectedChamp.Definition.PrizeCar.CarIds.Count > 1
                ? PrizeCarMode.Random
                : PrizeCarMode.Single;
            _suppressEvents = true;
            PrizeCarModeCombo.SelectedItem = _selectedChamp.Definition.PrizeCar.Mode;
            _suppressEvents = false;
        }

        RefreshPrizeCarList();
        MarkDirty();
    }

    private void RemovePrizeCar_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedChamp is null || PrizeCarList.SelectedItem is not SimpleCarItem item) return;
        _selectedChamp.Definition.PrizeCar.CarIds.RemoveAll(id => string.Equals(id, item.CarId, StringComparison.OrdinalIgnoreCase));
        RefreshPrizeCarList();
        MarkDirty();
    }

    #endregion

    #region Races Sub-Tab

    private void RefreshRaceList()
    {
        if (_selectedChamp is null || RaceList is null)
        {
            return;
        }

        var items = _selectedChamp.Definition.Races
            .Select((r, idx) => new RaceListItem(r, idx + 1))
            .ToList();

        _suppressEvents = true;
        try
        {
            RaceList.ItemsSource = items;
            if (_selectedRace is not null)
            {
                RaceList.SelectedItem = items.FirstOrDefault(i => ReferenceEquals(i.Race, _selectedRace));
            }
            else if (items.Count > 0)
            {
                RaceList.SelectedIndex = 0;
                _selectedRace = items[0].Race;
            }
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void RaceList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        _selectedRace = (RaceList.SelectedItem as RaceListItem)?.Race;
        RefreshRaceEditor();
    }

    private void AddRace_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedChamp is null) return;
        var num = _selectedChamp.Definition.Races.Count + 1;
        var defaultTrack = _installedTracks.FirstOrDefault();
        var defaultWeather = _weathers.Contains("3_clear", StringComparer.OrdinalIgnoreCase)
            ? "3_clear"
            : (_weathers.FirstOrDefault() ?? "3_clear");

        var race = new ChampionshipRace
        {
            Id = $"race_{num}",
            Name = $"Round {num}",
            TrackId = defaultTrack?.TrackId ?? string.Empty,
            TrackConfigId = defaultTrack?.ConfigId ?? string.Empty,
            Laps = 3,
            StartingPosition = 8,
            AiCount = 7,
            AiLevel = 85,
            AiAggression = 25,
            WeatherId = defaultWeather,
            TimeOfDay = "14:00",
            Payouts = _rewardCalculator.BuildDefaultPayouts(3, 7, 85)
        };

        _selectedChamp.Definition.Races.Add(race);
        _selectedRace = race;
        RefreshRaceList();
        RefreshRaceEditor();
        ChampionshipList.Items.Refresh();
        RefreshSummary();
        MarkDirty();
    }

    private void DuplicateRace_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedChamp is null || _selectedRace is null) return;
        var json = System.Text.Json.JsonSerializer.Serialize(_selectedRace, CareerPackageService.JsonOptions);
        var copy = System.Text.Json.JsonSerializer.Deserialize<ChampionshipRace>(json, CareerPackageService.JsonOptions)!;
        copy.Id = $"race_{_selectedChamp.Definition.Races.Count + 1}";
        copy.Name = $"{_selectedRace.Name} (Copy)";
        _selectedChamp.Definition.Races.Add(copy);
        _selectedRace = copy;
        RefreshRaceList();
        RefreshRaceEditor();
        ChampionshipList.Items.Refresh();
        RefreshSummary();
        MarkDirty();
    }

    private void DeleteRace_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedChamp is null || _selectedRace is null) return;
        _selectedChamp.Definition.Races.Remove(_selectedRace);
        _selectedRace = _selectedChamp.Definition.Races.FirstOrDefault();
        RefreshRaceList();
        RefreshRaceEditor();
        ChampionshipList.Items.Refresh();
        RefreshSummary();
        MarkDirty();
    }

    private void MoveRaceUp_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedChamp is null || _selectedRace is null) return;
        var races = _selectedChamp.Definition.Races;
        var idx = races.IndexOf(_selectedRace);
        if (idx <= 0) return;
        (races[idx - 1], races[idx]) = (races[idx], races[idx - 1]);
        RefreshRaceList();
        MarkDirty();
    }

    private void MoveRaceDown_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedChamp is null || _selectedRace is null) return;
        var races = _selectedChamp.Definition.Races;
        var idx = races.IndexOf(_selectedRace);
        if (idx < 0 || idx >= races.Count - 1) return;
        (races[idx + 1], races[idx]) = (races[idx], races[idx + 1]);
        RefreshRaceList();
        MarkDirty();
    }

    private void RefreshRaceEditor()
    {
        _suppressEvents = true;
        try
        {
            if (_selectedRace is null)
            {
                RaceEditPanel.IsEnabled = false;
                RaceTrackPhoto.Source = null;
                RaceTrackMetaText.Text = string.Empty;
                OpponentCarList.ItemsSource = null;
                return;
            }

            RaceEditPanel.IsEnabled = true;
            var r = _selectedRace;

            RaceIdBox.Text = r.Id;
            RaceNameBox.Text = r.Name;

            if (RaceTrackCombo.ItemsSource is IEnumerable<TrackOption> tracks)
            {
                var match = tracks.FirstOrDefault(t =>
                    string.Equals(t.Info.TrackId, r.TrackId, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(t.Info.ConfigId, r.TrackConfigId, StringComparison.OrdinalIgnoreCase));
                RaceTrackCombo.SelectedItem = match;
                UpdateTrackPreview(match?.Info);
            }

            RaceLapsBox.Text = r.Laps.ToString(CultureInfo.InvariantCulture);
            RaceAiCountBox.Text = r.AiCount.ToString(CultureInfo.InvariantCulture);
            RaceAiLevelBox.Text = r.AiLevel.ToString(CultureInfo.InvariantCulture);
            RaceStartPosBox.Text = r.StartingPosition.ToString(CultureInfo.InvariantCulture);
            RaceAiAggressionBox.Text = r.AiAggression.ToString(CultureInfo.InvariantCulture);

            RaceWeatherCombo.Text = r.WeatherId;
            RaceTimeCombo.Text = r.TimeOfDay;
            RaceSunAngleBox.Text = r.SunAngle?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            RaceTimeMultBox.Text = r.TimeMultiplier.ToString(CultureInfo.InvariantCulture);
            RaceGripBox.Text = r.TrackGripPercent.ToString(CultureInfo.InvariantCulture);
            RaceAmbientBox.Text = r.AmbientTempC.ToString(CultureInfo.InvariantCulture);
            RaceRoadTempBox.Text = r.RoadTempC.ToString(CultureInfo.InvariantCulture);
            RaceWindMinBox.Text = r.WindSpeedMinKmh.ToString(CultureInfo.InvariantCulture);
            RaceWindMaxBox.Text = r.WindSpeedMaxKmh.ToString(CultureInfo.InvariantCulture);
            RaceWindDirBox.Text = r.WindDirectionDeg.ToString(CultureInfo.InvariantCulture);

            Pay1Box.Text = r.Payouts.First.ToString(CultureInfo.InvariantCulture);
            Pay2Box.Text = r.Payouts.Second.ToString(CultureInfo.InvariantCulture);
            Pay3Box.Text = r.Payouts.Third.ToString(CultureInfo.InvariantCulture);
            Pay4Box.Text = r.Payouts.Fourth.ToString(CultureInfo.InvariantCulture);
            Pay5Box.Text = r.Payouts.Fifth.ToString(CultureInfo.InvariantCulture);
            PayOtherBox.Text = r.Payouts.Other.ToString(CultureInfo.InvariantCulture);
            PayFlBox.Text = r.Payouts.FastestLapBonus.ToString(CultureInfo.InvariantCulture);

            RefreshOpponentList();
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void UpdateTrackPreview(TrackInfo? info)
    {
        if (info is null)
        {
            RaceTrackPhoto.Source = null;
            RaceTrackMetaText.Text = string.IsNullOrWhiteSpace(_selectedRace?.TrackId)
                ? "Select a circuit and layout."
                : $"Track '{_selectedRace.TrackId}' ({_selectedRace.TrackConfigId}) is not installed in AC.";
            return;
        }

        RaceTrackPhoto.Source = _images.LoadThumbnail(info.PreviewImagePath ?? info.OutlineImagePath, 340);
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(info.Country)) parts.Add(info.Country);
        if (!string.IsNullOrWhiteSpace(info.City)) parts.Add(info.City);
        if (info.LengthText != "-") parts.Add(info.LengthText);
        if (info.PitBoxes.HasValue) parts.Add($"{info.PitBoxes.Value} pitboxes");
        parts.Add($"id: {info.Key}");
        RaceTrackMetaText.Text = string.Join("  •  ", parts);
    }

    private void RaceTrackCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || _selectedRace is null || RaceTrackCombo.SelectedItem is not TrackOption opt)
        {
            return;
        }

        _selectedRace.TrackId = opt.Info.TrackId;
        _selectedRace.TrackConfigId = opt.Info.ConfigId;
        UpdateTrackPreview(opt.Info);
        RaceList.Items.Refresh();
        MarkDirty();
    }

    private void RaceWeatherCombo_Changed(object sender, EventArgs e)
    {
        if (_suppressEvents || _selectedRace is null) return;
        var val = (RaceWeatherCombo.SelectedItem as string) ?? RaceWeatherCombo.Text.Trim();
        if (!string.IsNullOrWhiteSpace(val))
        {
            _selectedRace.WeatherId = val;
            MarkDirty();
        }
    }

    private void RaceTimeCombo_Changed(object sender, EventArgs e)
    {
        if (_suppressEvents || _selectedRace is null) return;
        var val = (RaceTimeCombo.SelectedItem as string) ?? RaceTimeCombo.Text.Trim();
        if (!string.IsNullOrWhiteSpace(val))
        {
            _selectedRace.TimeOfDay = val;
            MarkDirty();
        }
    }

    private void RaceField_Changed(object sender, TextChangedEventArgs e)
    {
        if (_suppressEvents || _selectedRace is null) return;
        var r = _selectedRace;

        r.Id = RaceIdBox.Text.Trim();
        r.Name = RaceNameBox.Text.Trim();
        if (int.TryParse(RaceLapsBox.Text.Trim(), out var laps)) r.Laps = Math.Clamp(laps, 1, 99);
        if (int.TryParse(RaceAiCountBox.Text.Trim(), out var aiCount)) r.AiCount = Math.Clamp(aiCount, 0, 19);
        if (int.TryParse(RaceAiLevelBox.Text.Trim(), out var aiLevel)) r.AiLevel = Math.Clamp(aiLevel, 50, 100);
        if (int.TryParse(RaceStartPosBox.Text.Trim(), out var startPos)) r.StartingPosition = Math.Clamp(startPos, 1, 20);
        if (int.TryParse(RaceAiAggressionBox.Text.Trim(), out var aggr)) r.AiAggression = Math.Clamp(aggr, 0, 100);

        r.SunAngle = ParseOptionalInt(RaceSunAngleBox.Text);
        if (double.TryParse(RaceTimeMultBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var mult) && mult > 0)
        {
            r.TimeMultiplier = mult;
        }

        if (int.TryParse(RaceGripBox.Text.Trim(), out var grip)) r.TrackGripPercent = Math.Clamp(grip, 80, 100);
        if (int.TryParse(RaceAmbientBox.Text.Trim(), out var amb)) r.AmbientTempC = amb;
        if (int.TryParse(RaceRoadTempBox.Text.Trim(), out var road)) r.RoadTempC = road;
        if (int.TryParse(RaceWindMinBox.Text.Trim(), out var wMin)) r.WindSpeedMinKmh = Math.Max(0, wMin);
        if (int.TryParse(RaceWindMaxBox.Text.Trim(), out var wMax)) r.WindSpeedMaxKmh = Math.Max(0, wMax);
        if (int.TryParse(RaceWindDirBox.Text.Trim(), out var wDir)) r.WindDirectionDeg = wDir;

        if (int.TryParse(Pay1Box.Text.Trim(), out var p1) && p1 >= 0) r.Payouts.First = p1;
        if (int.TryParse(Pay2Box.Text.Trim(), out var p2) && p2 >= 0) r.Payouts.Second = p2;
        if (int.TryParse(Pay3Box.Text.Trim(), out var p3) && p3 >= 0) r.Payouts.Third = p3;
        if (int.TryParse(Pay4Box.Text.Trim(), out var p4) && p4 >= 0) r.Payouts.Fourth = p4;
        if (int.TryParse(Pay5Box.Text.Trim(), out var p5) && p5 >= 0) r.Payouts.Fifth = p5;
        if (int.TryParse(PayOtherBox.Text.Trim(), out var po) && po >= 0) r.Payouts.Other = po;
        if (int.TryParse(PayFlBox.Text.Trim(), out var pfl) && pfl >= 0) r.Payouts.FastestLapBonus = pfl;

        RaceList.Items.Refresh();
        MarkDirty();
    }

    private void SetStartPole_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedRace is null) return;
        RaceStartPosBox.Text = "1";
    }

    private void SetStartMid_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedRace is null) return;
        var total = 1 + _selectedRace.AiCount;
        RaceStartPosBox.Text = Math.Max(1, (total + 1) / 2).ToString(CultureInfo.InvariantCulture);
    }

    private void SetStartBack_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedRace is null) return;
        RaceStartPosBox.Text = (1 + _selectedRace.AiCount).ToString(CultureInfo.InvariantCulture);
    }

    private void AutoCalcRacePayouts_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedRace is null) return;
        _selectedRace.Payouts = _rewardCalculator.BuildDefaultPayouts(
            _selectedRace.Laps, _selectedRace.AiCount, _selectedRace.AiLevel);
        RefreshRaceEditor();
        MarkDirty();
    }

    private void RefreshOpponentList()
    {
        if (_selectedRace is null)
        {
            OpponentCarList.ItemsSource = null;
            return;
        }

        OpponentCarList.ItemsSource = BuildCarDisplayItems(_selectedRace.OpponentCarIds);
    }

    private void AddOpponentCars_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedRace is null) return;
        var picked = ShowCarPicker("Select Potential AI Opponents");
        if (picked.Count == 0) return;

        foreach (var id in picked)
        {
            if (!_selectedRace.OpponentCarIds.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                _selectedRace.OpponentCarIds.Add(id);
            }
        }

        RefreshOpponentList();
        MarkDirty();
    }

    private void AddEligibleOpponents_Click(object sender, RoutedEventArgs e)
    {
        if (_package is null || _selectedChamp is null || _selectedRace is null) return;
        var conditions = _selectedRace.OverrideEntryConditions ?? _selectedChamp.Definition.EntryConditions;
        var added = 0;

        foreach (var car in _package.CarList.Cars)
        {
            _installedCarsById.TryGetValue(car.CarId, out var info);
            if (_eligibilityService.Check(car.CarId, conditions, car, info).IsEligible
                && !_selectedRace.OpponentCarIds.Contains(car.CarId, StringComparer.OrdinalIgnoreCase))
            {
                _selectedRace.OpponentCarIds.Add(car.CarId);
                added++;
            }
        }

        RefreshOpponentList();
        if (added > 0)
        {
            MarkDirty();
        }

        StatusText.Text = $"Added {added} eligible car(s) to the opponent pool.";
    }

    private void RemoveOpponentCar_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedRace is null || OpponentCarList.SelectedItem is not SimpleCarItem item) return;
        _selectedRace.OpponentCarIds.RemoveAll(id => string.Equals(id, item.CarId, StringComparison.OrdinalIgnoreCase));
        RefreshOpponentList();
        MarkDirty();
    }

    private void ClearOpponents_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedRace is null) return;
        _selectedRace.OpponentCarIds.Clear();
        RefreshOpponentList();
        MarkDirty();
    }

    #endregion

    #region Helpers & View Models

    private IReadOnlyList<string> ShowCarPicker(string title)
    {
        var careerIds = _package?.CarList.Cars
            .Select(c => c.CarId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var items = new List<CarPickerDialog.CarPickerItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (_package is not null)
        {
            foreach (var car in _package.CarList.Cars)
            {
                seen.Add(car.CarId);
                _installedCarsById.TryGetValue(car.CarId, out var info);
                items.Add(new CarPickerDialog.CarPickerItem
                {
                    CarId = car.CarId,
                    DisplayName = string.IsNullOrWhiteSpace(car.DisplayName) ? (info?.DisplayName ?? car.CarId) : car.DisplayName,
                    Subtitle = $"{car.Brand} | {car.Country} | {car.CarClass} | {(car.Bhp?.ToString() ?? "?")} bhp",
                    InCareer = true,
                    Thumbnail = _images.LoadThumbnail(info?.PreviewImagePath, 180)
                });
            }
        }

        foreach (var info in _installedCars)
        {
            if (!seen.Add(info.CarId)) continue;
            items.Add(new CarPickerDialog.CarPickerItem
            {
                CarId = info.CarId,
                DisplayName = info.DisplayName,
                Subtitle = $"{info.Brand} | {info.Country} | {info.CarClass} | {info.BhpText}",
                InCareer = careerIds.Contains(info.CarId),
                Thumbnail = _images.LoadThumbnail(info.PreviewImagePath, 180)
            });
        }

        var dlg = new CarPickerDialog(title, items.OrderBy(i => i.DisplayName, StringComparer.OrdinalIgnoreCase).ToList(), onlyCareerDefault: careerIds.Count > 0)
        {
            Owner = this
        };
        return dlg.ShowDialog() == true ? dlg.SelectedCarIds : Array.Empty<string>();
    }

    private List<SimpleCarItem> BuildCarDisplayItems(IEnumerable<string> carIds)
    {
        var careerById = _package?.CarList.Cars.ToDictionary(c => c.CarId, StringComparer.OrdinalIgnoreCase)
                         ?? new Dictionary<string, CareerCarEntry>(StringComparer.OrdinalIgnoreCase);

        var list = new List<SimpleCarItem>();
        foreach (var id in carIds)
        {
            careerById.TryGetValue(id, out var entry);
            _installedCarsById.TryGetValue(id, out var info);
            var name = !string.IsNullOrWhiteSpace(entry?.DisplayName) ? entry!.DisplayName : (info?.DisplayName ?? id);
            var installedTag = (_installedCars.Count > 0 && info is null) ? " [NOT INSTALLED]" : string.Empty;
            var subtitle = $"{entry?.Brand ?? info?.Brand} | {entry?.Country ?? info?.Country} | {entry?.CarClass ?? info?.CarClass}{installedTag}";
            list.Add(new SimpleCarItem(id, name, subtitle, _images.LoadThumbnail(info?.PreviewImagePath, 160)));
        }

        return list;
    }

    private static List<string> SplitCsv(string text)
    {
        return text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static int? ParseOptionalInt(string text)
    {
        var trimmed = text.Trim();
        return string.IsNullOrEmpty(trimmed)
            ? null
            : int.TryParse(trimmed, out var val) ? val : null;
    }

    private sealed record StarterCarOption(string? CarId, string Label);

    private sealed class TrackOption
    {
        public TrackOption(TrackInfo info) => Info = info;
        public TrackInfo Info { get; }
        public string Label => string.IsNullOrEmpty(Info.ConfigId)
            ? $"{Info.DisplayName} [{Info.TrackId}]"
            : $"{Info.DisplayName} [{Info.TrackId} / {Info.ConfigId}]";
    }

    private sealed class SimpleCarItem
    {
        public SimpleCarItem(string carId, string displayName, string subtitle, BitmapImage? thumbnail)
        {
            CarId = carId;
            DisplayName = displayName;
            Subtitle = subtitle;
            Thumbnail = thumbnail;
        }

        public string CarId { get; }
        public string DisplayName { get; }
        public string Subtitle { get; }
        public BitmapImage? Thumbnail { get; }
    }

    private sealed class AcCarCardItem : System.ComponentModel.INotifyPropertyChanged
    {
        public AcCarCardItem(CarInfo info, bool isIncluded, BitmapImage? thumbnail)
        {
            Info = info;
            _isIncluded = isIncluded;
            Thumbnail = thumbnail;
        }

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        public CarInfo Info { get; }
        public BitmapImage? Thumbnail { get; }
        public string CarId => Info.CarId;
        public string DisplayName => Info.DisplayName;
        public string MetaLine => $"{Info.Brand}{(string.IsNullOrWhiteSpace(Info.Country) ? "" : $" • {Info.Country}")}";
        public string SpecsLine => $"{Info.CarClass} • {Info.BhpText} • {Info.WeightText}";

        private bool _isIncluded;
        public bool IsIncluded
        {
            get => _isIncluded;
            set
            {
                if (_isIncluded == value) return;
                _isIncluded = value;
                RefreshVisual();
            }
        }

        public Brush CardBorderBrush => IsIncluded
            ? new SolidColorBrush(Color.FromRgb(27, 110, 45))
            : new SolidColorBrush(Color.FromRgb(210, 210, 210));

        public Brush CardBackgroundBrush => IsIncluded
            ? new SolidColorBrush(Color.FromRgb(240, 250, 242))
            : Brushes.White;

        public void RefreshVisual()
        {
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsIncluded)));
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(CardBorderBrush)));
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(CardBackgroundBrush)));
        }
    }

    private sealed class CareerCarRow
    {
        public CareerCarRow(CareerCarEntry entry, bool isInstalled, BitmapImage? thumbnail)
        {
            Entry = entry;
            IsInstalled = isInstalled;
            Thumbnail = thumbnail;
        }

        public CareerCarEntry Entry { get; }
        public bool IsInstalled { get; }
        public BitmapImage? Thumbnail { get; }
        public string InstalledStatus => IsInstalled ? "OK" : "MISSING";
        public string DisplayName => string.IsNullOrWhiteSpace(Entry.DisplayName) ? Entry.CarId : Entry.DisplayName;
        public string Country => Entry.Country;
        public string NewPriceDisplay => Entry.CanBuyNew ? $"{Entry.Price:N0}" : "-";
        public string UsedPriceDisplay => Entry.CanBuyAftermarket ? $"{Entry.EffectiveAftermarketPrice:N0}" : "-";
        public string Availability => Entry.Availability.ToString();
    }

    private sealed class ChampListItem
    {
        public ChampListItem(ChampionshipFileEntry entry) => Entry = entry;
        public ChampionshipFileEntry Entry { get; }
        public string Name => Entry.Definition.Name;
        public string Subtitle => $"{Entry.Definition.Category} • {Entry.Definition.Races.Count} race(s) • Prize: {Entry.Definition.PrizeCar.Mode}";
    }

    private sealed class RaceListItem
    {
        public RaceListItem(ChampionshipRace race, int number)
        {
            Race = race;
            Number = number;
        }

        public ChampionshipRace Race { get; }
        public int Number { get; }
        public string Title => $"{Number}. {Race.Name}";
        public string Subtitle => $"{(string.IsNullOrEmpty(Race.TrackConfigId) ? Race.TrackId : $"{Race.TrackId}/{Race.TrackConfigId}")} • {Race.Laps}L • {Race.TimeOfDay}";
    }

    #endregion
}
