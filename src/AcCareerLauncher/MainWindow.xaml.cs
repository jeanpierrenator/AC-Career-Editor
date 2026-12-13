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

    private readonly AcPathService _pathService = new();
    private readonly RaceIniWriter _iniWriter = new();
    private readonly GameLauncher _launcher = new();
    private readonly RaceResultReader _resultReader = new();
    private readonly LogService _log = new();
    private AppSettings _settings;
    private CancellationTokenSource? _monitorCts;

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

            if (!int.TryParse(AiCountBox.Text.Trim(), out var aiCount) || aiCount < 0 || aiCount > 19)
            {
                _log.Error("AI Cars must be a number between 0 and 19.");
                return;
            }

            if (!int.TryParse(AiLevelBox.Text.Trim(), out var aiLevel) || aiLevel < 50 || aiLevel > 100)
            {
                _log.Error("AI Level must be a number between 50 and 100.");
                return;
            }

            var acRoot = AcPathBox.Text.Trim();
            var carId = CarCombo.SelectedItem as string ?? throw new InvalidOperationException("No car selected.");
            var trackId = TrackCombo.SelectedItem as string ?? throw new InvalidOperationException("No track selected.");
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

            _iniWriter.Write(config);
            var layoutDisplay = string.IsNullOrEmpty(config.TrackConfigId) ? DefaultLayoutLabel : config.TrackConfigId;
            _log.Info($"race.ini written to {_iniWriter.GetRaceIniPath()}");
            _log.Info($"Session: {config.CarId} (skin: '{config.SkinId}') @ {config.TrackId}/{layoutDisplay}, weather: {config.WeatherId}, {config.Laps} lap(s), {config.AiCount} AI @ {config.AiLevel}%.");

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

            await MonitorSessionAsync(process, exeName, lastSnapshot, ct);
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
        CancellationToken ct)
    {
        var resultLogged = false;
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
                if (TryLogUpdatedResult(ref lastSnapshot))
                {
                    resultLogged = true;
                    resultDetectedAtUtc ??= DateTime.UtcNow;
                }
            }

            if (process.HasExited)
            {
                await Task.Delay(300, ct);
                if (TryLogUpdatedResult(ref lastSnapshot))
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

    private bool TryLogUpdatedResult(ref RaceResultReader.FileSnapshot lastSnapshot)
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
}