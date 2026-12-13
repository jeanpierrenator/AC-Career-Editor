using System.IO;
using System.Windows;
using System.Windows.Controls;
using AcCareerLauncher.Models;
using AcCareerLauncher.Services;
using Microsoft.Win32;

namespace AcCareerLauncher;

public partial class MainWindow : Window
{
    private const string DefaultLayoutLabel = "(default)";

    private readonly AcPathService _pathService = new();
    private readonly RaceIniWriter _iniWriter = new();
    private readonly GameLauncher _launcher = new();
    private readonly LogService _log = new();
    private AppSettings _settings;

    public MainWindow()
    {
        InitializeComponent();
        _settings = AppSettings.Load();
        _log.Logged += message => Dispatcher.Invoke(() =>
        {
            LogList.Items.Add(message);
            LogList.ScrollIntoView(LogList.Items[^1]);
        });

        if (!string.IsNullOrWhiteSpace(_settings.AcRootPath))
        {
            AcPathBox.Text = _settings.AcRootPath;
        }

        ValidateAcPath(log: false);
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

    private void TrackCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        LoadTrackConfigs();
    }

    private void ValidateAcPath(bool log)
    {
        var path = AcPathBox.Text.Trim();

        if (_pathService.IsAcRoot(path))
        {
            _settings.AcRootPath = path;
            _settings.Save();

            PopulateCarsAndTracks();
            LaunchButton.IsEnabled = CarCombo.Items.Count > 0 && TrackCombo.Items.Count > 0;

            if (log)
            {
                _log.Info($"AC root accepted: {path}");
                _log.Info($"Found {CarCombo.Items.Count} car(s), {TrackCombo.Items.Count} track(s).");
            }
        }
        else
        {
            CarCombo.Items.Clear();
            TrackCombo.Items.Clear();
            ConfigCombo.Items.Clear();
            LaunchButton.IsEnabled = false;

            if (log)
            {
                _log.Error($"Not a valid Assetto Corsa folder (expected content/cars, apps and acs.exe): '{path}'");
            }
        }
    }

    private void PopulateCarsAndTracks()
    {
        var path = AcPathBox.Text.Trim();

        CarCombo.Items.Clear();
        foreach (var car in _pathService.ListCars(path))
        {
            CarCombo.Items.Add(car);
        }

        TrackCombo.Items.Clear();
        foreach (var track in _pathService.ListTracks(path))
        {
            TrackCombo.Items.Add(track);
        }

        if (CarCombo.Items.Count > 0)
        {
            CarCombo.SelectedIndex = 0;
        }

        if (TrackCombo.Items.Count > 0)
        {
            TrackCombo.SelectedIndex = 0;
        }

        LoadTrackConfigs();
    }

    private void LoadTrackConfigs()
    {
        ConfigCombo.Items.Clear();

        var trackId = TrackCombo.SelectedItem as string;
        if (trackId is null)
        {
            ConfigCombo.IsEnabled = false;
            return;
        }

        var configs = _pathService.ListTrackConfigs(AcPathBox.Text.Trim(), trackId);
        if (configs.Count == 0)
        {
            ConfigCombo.Items.Add(DefaultLayoutLabel);
            ConfigCombo.SelectedIndex = 0;
            ConfigCombo.IsEnabled = false;
            return;
        }

        foreach (var config in configs)
        {
            ConfigCombo.Items.Add(config);
        }

        ConfigCombo.IsEnabled = true;
        ConfigCombo.SelectedIndex = 0;
    }

    private async void LaunchButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!int.TryParse(LapsBox.Text.Trim(), out var laps) || laps < 1 || laps > 99)
            {
                _log.Error("Laps must be a number between 1 and 99.");
                return;
            }

            var acRoot = AcPathBox.Text.Trim();
            var carId = CarCombo.SelectedItem as string ?? throw new InvalidOperationException("No car selected.");
            var trackId = TrackCombo.SelectedItem as string ?? throw new InvalidOperationException("No track selected.");
            var selectedLayout = ConfigCombo.SelectedItem as string;
            var trackConfigId = string.IsNullOrEmpty(selectedLayout) || selectedLayout == DefaultLayoutLabel
                ? string.Empty
                : selectedLayout;

            var config = new TestRaceConfig
            {
                CarId = carId,
                SkinId = _pathService.GetDefaultSkinId(acRoot, carId),
                TrackId = trackId,
                TrackConfigId = trackConfigId,
                WeatherId = _pathService.GetDefaultWeatherId(acRoot),
                Laps = laps
            };

            _iniWriter.Write(config);
            var layoutDisplay = string.IsNullOrEmpty(config.TrackConfigId) ? DefaultLayoutLabel : config.TrackConfigId;
            _log.Info($"race.ini written to {_iniWriter.GetRaceIniPath()}");
            _log.Info($"Session: {config.CarId} (skin: '{config.SkinId}') @ {config.TrackId}/{layoutDisplay}, weather: {config.WeatherId}, {config.Laps} lap(s).");

            var starterExe = _launcher.ResolveStarterExe(acRoot)
                               ?? throw new InvalidOperationException("Neither acs.exe nor AssettoCorsa.exe found in the AC folder.");

            using var process = _launcher.Launch(acRoot, starterExe);
            var exeName = Path.GetFileName(starterExe);
            _log.Info($"Started {exeName} (PID {process.Id}).");

            await process.WaitForExitAsync();
            if (process.ExitCode == 0)
            {
                _log.Info($"{exeName} exited normally (code 0).");
            }
            else
            {
                _log.Error($"{exeName} exited with code {process.ExitCode}. Check Documents\\Assetto Corsa\\logs\\log.txt or the latest .report file for details.");
            }
        }
        catch (Exception ex)
        {
            _log.Error(ex.Message);
        }
    }
}