using System.IO;
using System.Windows;
using System.Windows.Controls;
using AcCareerLauncher.Models;
using AcCareerLauncher.Services;
using Microsoft.Win32;

namespace AcCareerLauncher;

public partial class MainWindow : Window
{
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
            return;
        }

        foreach (var config in _pathService.ListTrackConfigs(AcPathBox.Text.Trim(), trackId))
        {
            ConfigCombo.Items.Add(config);
        }

        if (ConfigCombo.Items.Count > 0)
        {
            ConfigCombo.SelectedIndex = 0;
        }
    }

    private void LaunchButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!int.TryParse(LapsBox.Text.Trim(), out var laps) || laps < 1 || laps > 99)
            {
                _log.Error("Laps must be a number between 1 and 99.");
                return;
            }

            var carId = CarCombo.SelectedItem as string ?? throw new InvalidOperationException("No car selected.");

            var config = new TestRaceConfig
            {
                CarId = carId,
                SkinId = _pathService.GetDefaultSkinId(AcPathBox.Text.Trim(), carId),
                TrackId = TrackCombo.SelectedItem as string ?? throw new InvalidOperationException("No track selected."),
                TrackConfigId = ConfigCombo.SelectedItem as string ?? throw new InvalidOperationException("No track layout selected."),
                Laps = laps
            };

            _iniWriter.Write(config);
            _log.Info($"race.ini written to {_iniWriter.GetRaceIniPath()}");
            _log.Info($"Session: {config.CarId} @ {config.TrackId}/{config.TrackConfigId}, {config.Laps} lap(s).");

            var starterExe = _launcher.ResolveStarterExe(AcPathBox.Text.Trim())
                               ?? throw new InvalidOperationException("Neither acs.exe nor AssettoCorsa.exe found in the AC folder.");

            var process = _launcher.Launch(AcPathBox.Text.Trim(), starterExe);
            _log.Info($"Started {Path.GetFileName(starterExe)} (PID {process.Id}).");
            _log.Info("If nothing happens, check that Content Manager and CSP are installed in this AC folder.");
        }
        catch (Exception ex)
        {
            _log.Error(ex.Message);
        }
    }
}