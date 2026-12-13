using System.IO;
using System.Text.Json;
using AcCareerLauncher.Models;

namespace AcCareerLauncher.Services;

/// <summary>
/// Snapshots and parses Assetto Corsa's post-session output file
/// (Documents/Assetto Corsa/out/race_out.json).
/// AC only writes this file when a session exits and overwrites it on the next launch,
/// so callers should snapshot before starting acs.exe and read right after it exits.
/// </summary>
public class RaceResultReader
{
    public readonly record struct FileSnapshot(bool Existed, DateTime LastWriteTimeUtc, long Length);

    public string GetRaceOutPath()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(documents, "Assetto Corsa", "out", "race_out.json");
    }

    public FileSnapshot CaptureSnapshot()
    {
        var path = GetRaceOutPath();
        if (!File.Exists(path))
        {
            return new FileSnapshot(false, DateTime.MinValue, 0);
        }

        var info = new FileInfo(path);
        return new FileSnapshot(true, info.LastWriteTimeUtc, info.Length);
    }

    /// <summary>
    /// Returns the parsed result only if race_out.json was created or updated after the snapshot.
    /// Returns null if no new file was written (e.g. player quit before loading or game crashed).
    /// </summary>
    public RaceResult? TryReadUpdatedResult(FileSnapshot beforeLaunch)
    {
        var path = GetRaceOutPath();
        if (!File.Exists(path))
        {
            return null;
        }

        var info = new FileInfo(path);
        var updated = !beforeLaunch.Existed
                      || info.LastWriteTimeUtc > beforeLaunch.LastWriteTimeUtc
                      || info.Length != beforeLaunch.Length;

        if (!updated)
        {
            return null;
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        var json = reader.ReadToEnd();
        return string.IsNullOrWhiteSpace(json) ? null : Parse(json);
    }

    public static RaceResult Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var track = GetString(root, "track");
        var players = ParsePlayers(root);

        // Prefer the Race session (type == 3) when multiple sessions exist; otherwise use the last session.
        var sessionElement = SelectSession(root);
        var sessionName = sessionElement.HasValue ? GetString(sessionElement.Value, "name") : string.Empty;
        var sessionType = sessionElement.HasValue ? GetInt(sessionElement.Value, "type") : 0;

        var scope = sessionElement ?? root;
        var lapStats = CollectLapStats(scope);
        ApplyBestLapsFallback(scope, lapStats);

        var (order, rawRaceResultInfo) = ResolveFinishingOrder(scope, root, players.Count, lapStats);
        var standings = new List<DriverResult>(order.Count);

        for (var i = 0; i < order.Count; i++)
        {
            var carIdx = order[i];
            var player = carIdx >= 0 && carIdx < players.Count ? players[carIdx] : default;
            lapStats.TryGetValue(carIdx, out var stats);

            standings.Add(new DriverResult
            {
                Position = i + 1,
                CarIndex = carIdx,
                DriverName = string.IsNullOrWhiteSpace(player.Name) ? $"Car {carIdx}" : player.Name,
                CarId = player.Car,
                SkinId = player.Skin,
                LapsCompleted = stats?.LapsCompleted ?? 0,
                BestLapMs = stats?.BestLapMs,
                TotalTimeMs = stats?.TotalTimeMs
            });
        }

        return new RaceResult
        {
            TrackId = track,
            SessionName = sessionName,
            SessionType = sessionType,
            RawRaceResultInfo = rawRaceResultInfo,
            Standings = standings
        };
    }

    public static string FormatLapTime(int? ms)
    {
        if (ms is null or <= 0)
        {
            return "--:--.---";
        }

        var span = TimeSpan.FromMilliseconds(ms.Value);
        return span.TotalHours >= 1
            ? $"{(int)span.TotalHours}:{span.Minutes:D2}:{span.Seconds:D2}.{span.Milliseconds:D3}"
            : $"{span.Minutes}:{span.Seconds:D2}.{span.Milliseconds:D3}";
    }

    private readonly record struct PlayerInfo(string Name, string Car, string Skin);

    private sealed class CarLapStats
    {
        public int LapsCompleted { get; set; }
        public int? BestLapMs { get; set; }
        public int TotalTimeMsInternal { get; set; }
        public int? TotalTimeMs => LapsCompleted > 0 && TotalTimeMsInternal > 0 ? TotalTimeMsInternal : null;
    }

    private static List<PlayerInfo> ParsePlayers(JsonElement root)
    {
        var list = new List<PlayerInfo>();
        if (!TryGetPropertyIgnoreCase(root, "players", out var playersEl) || playersEl.ValueKind != JsonValueKind.Array)
        {
            return list;
        }

        foreach (var item in playersEl.EnumerateArray())
        {
            list.Add(new PlayerInfo(
                GetString(item, "name"),
                GetString(item, "car"),
                GetString(item, "skin")));
        }

        return list;
    }

    private static JsonElement? SelectSession(JsonElement root)
    {
        if (!TryGetPropertyIgnoreCase(root, "sessions", out var sessionsEl) || sessionsEl.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        JsonElement? last = null;
        foreach (var session in sessionsEl.EnumerateArray())
        {
            last = session;
            if (GetInt(session, "type") == 3)
            {
                return session;
            }
        }

        return last;
    }

    private static Dictionary<int, CarLapStats> CollectLapStats(JsonElement scope)
    {
        var map = new Dictionary<int, CarLapStats>();
        if (!TryGetPropertyIgnoreCase(scope, "laps", out var lapsEl) || lapsEl.ValueKind != JsonValueKind.Array)
        {
            return map;
        }

        foreach (var lap in lapsEl.EnumerateArray())
        {
            var carIdx = TryGetInt(lap, "car") ?? TryGetInt(lap, "carId");
            if (carIdx is null)
            {
                continue;
            }

            var timeMs = TryGetInt(lap, "time") ?? TryGetInt(lap, "laptime") ?? 0;
            var cuts = TryGetInt(lap, "cuts") ?? 0;

            if (!map.TryGetValue(carIdx.Value, out var stats))
            {
                stats = new CarLapStats();
                map[carIdx.Value] = stats;
            }

            if (timeMs > 0)
            {
                stats.LapsCompleted++;
                stats.TotalTimeMsInternal += timeMs;

                if (cuts == 0 && (stats.BestLapMs is null || timeMs < stats.BestLapMs.Value))
                {
                    stats.BestLapMs = timeMs;
                }
            }
        }

        return map;
    }

    private static void ApplyBestLapsFallback(JsonElement scope, Dictionary<int, CarLapStats> map)
    {
        if (!TryGetPropertyIgnoreCase(scope, "bestLaps", out var bestLapsEl) || bestLapsEl.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var best in bestLapsEl.EnumerateArray())
        {
            var carIdx = TryGetInt(best, "car") ?? TryGetInt(best, "carId");
            var timeMs = TryGetInt(best, "time") ?? TryGetInt(best, "laptime");
            if (carIdx is null || timeMs is null or <= 0)
            {
                continue;
            }

            if (!map.TryGetValue(carIdx.Value, out var stats))
            {
                stats = new CarLapStats();
                map[carIdx.Value] = stats;
            }

            if (stats.BestLapMs is null || timeMs.Value < stats.BestLapMs.Value)
            {
                stats.BestLapMs = timeMs.Value;
            }
        }
    }

    private static (List<int> Order, string RawInfo) ResolveFinishingOrder(
        JsonElement scope,
        JsonElement root,
        int playerCount,
        Dictionary<int, CarLapStats> stats)
    {
        var order = new List<int>();
        var seen = new HashSet<int>();
        string rawInfo;

        if (TryGetPropertyIgnoreCase(scope, "raceResult", out var resultEl)
            || TryGetPropertyIgnoreCase(root, "raceResult", out resultEl))
        {
            rawInfo = $"raceResult={resultEl.GetRawText()}";
            if (resultEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in resultEl.EnumerateArray())
                {
                    if (entry.ValueKind == JsonValueKind.Number && entry.TryGetInt32(out var idx) && seen.Add(idx))
                    {
                        order.Add(idx);
                    }
                }
            }
        }
        else
        {
            var keys = scope.ValueKind == JsonValueKind.Object
                ? string.Join(",", scope.EnumerateObject().Select(p => p.Name))
                : scope.ValueKind.ToString();
            rawInfo = $"raceResult=missing (scopeKeys=[{keys}])";
        }

        // Include any cars missing from raceResult, sorted by laps desc then total time asc.
        var remaining = Enumerable.Range(0, playerCount)
            .Concat(stats.Keys)
            .Distinct()
            .Where(idx => !seen.Contains(idx))
            .OrderByDescending(idx => stats.TryGetValue(idx, out var s) ? s.LapsCompleted : 0)
            .ThenBy(idx => stats.TryGetValue(idx, out var s) && s.TotalTimeMs.HasValue ? s.TotalTimeMs.Value : int.MaxValue)
            .ThenBy(idx => idx);

        order.AddRange(remaining);
        return (order, rawInfo);
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty(name, out value))
            {
                return true;
            }

            foreach (var prop in element.EnumerateObject())
            {
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static string GetString(JsonElement element, string name)
    {
        return TryGetPropertyIgnoreCase(element, name, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString() ?? string.Empty
            : string.Empty;
    }

    private static int GetInt(JsonElement element, string name)
    {
        return TryGetInt(element, name) ?? 0;
    }

    private static int? TryGetInt(JsonElement element, string name)
    {
        return TryGetPropertyIgnoreCase(element, name, out var prop)
               && prop.ValueKind == JsonValueKind.Number
               && prop.TryGetInt32(out var val)
            ? val
            : null;
    }
}
