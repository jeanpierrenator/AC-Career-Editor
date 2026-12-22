using System.Globalization;
using System.IO;
using System.Text;
using AcCareerCore.Models;

namespace AcCareerCore.Services;

/// <summary>
/// Pure static patchers applied to a freshly rebuilt clone data/ folder.
/// Every apply rebuilds data/ from the untouched stock cache first, so each patcher only
/// needs to be correct for a single pass over stock values (no cumulative patching).
/// All float parsing/formatting uses InvariantCulture.
/// </summary>
public static class IniLutPatcher
{
    // Peak power: HP = RPM * TorqueNm / 7121.
    private const double HpTorqueConstant = 7121.0;

    private static readonly Dictionary<TurboLevel, (double Boost, double Factor)> TurboSpecs = new()
    {
        [TurboLevel.Street] = (0.55, 1.15),
        [TurboLevel.Sport] = (0.85, 1.35),
        [TurboLevel.Race] = (1.20, 1.60)
    };

    public static void PatchEngine(string cloneDataDir, int stage)
    {
        var powerFactor = TuningPricing.EnginePowerFactor(stage);
        var limiterFactor = TuningPricing.LimiterFactor(stage);
        if (powerFactor <= 1.0 && limiterFactor <= 1.0)
        {
            return;
        }

        var powerPath = Path.Combine(cloneDataDir, "power.lut");
        if (powerFactor > 1.0 && File.Exists(powerPath))
        {
            PatchPowerLut(powerPath, powerFactor);
        }

        var enginePath = Path.Combine(cloneDataDir, "engine.ini");
        if (limiterFactor > 1.0 && File.Exists(enginePath))
        {
            var ini = IniFile.Load(enginePath);
            if (ini.Find("ENGINE_DATA") is { } section && section.TryGetFloat("LIMITER", out var limiter))
            {
                section.Set("LIMITER", Format(limiter * limiterFactor));
                ini.Save(enginePath);
            }
        }
    }

    public static void PatchTurbo(string cloneDataDir, TurboLevel level)
    {
        if (level == TurboLevel.None || !TurboSpecs.TryGetValue(level, out var spec))
        {
            return;
        }

        var enginePath = Path.Combine(cloneDataDir, "engine.ini");
        if (!File.Exists(enginePath))
        {
            return;
        }

        var ini = IniFile.Load(enginePath);
        var turbo = ini.Find("TURBO_0");
        double boost;

        if (turbo is not null && turbo.TryGetFloat("MAX_BOOST", out var existingBoost))
        {
            boost = existingBoost * spec.Factor;
            turbo.Set("MAX_BOOST", Format(boost));
            if (turbo.TryGetFloat("WASTEGATE", out var wastegate))
            {
                turbo.Set("WASTEGATE", Format(wastegate * spec.Factor));
            }

            ini.Save(enginePath);
        }
        else
        {
            // NA car: inject a standard [TURBO_0] block sized from the tier's base boost.
            boost = spec.Boost;
            var limiter = ini.Find("ENGINE_DATA") is { } eng && eng.TryGetFloat("LIMITER", out var lim) ? lim : 10_000.0;

            turbo ??= ini.GetOrCreateSection("TURBO_0");
            turbo.Set("MAX_BOOST", Format(boost));
            turbo.Set("WASTEGATE", Format(boost * 0.95));
            turbo.Set("REFERENCE_RPM", Format(Math.Max(1_000, limiter * 0.55)));
            turbo.Set("LAG_DN", "0.985");
            turbo.Set("LAG_UP", "0.99");
            turbo.Set("GAMMA", "2.5");
            turbo.Set("COCKPIT_ADJUSTABLE", "1");
            ini.Save(enginePath);
        }

        ApplyTurboSetup(Path.Combine(cloneDataDir, "setup.ini"), boost);
    }

    public static void PatchGearbox(string cloneDataDir, GearboxType type)
    {
        if (type == GearboxType.Stock)
        {
            return;
        }

        var gearboxPath = new[] { "gearbox.ini", "drivetrain.ini" }
            .Select(name => Path.Combine(cloneDataDir, name))
            .FirstOrDefault(File.Exists);

        if (gearboxPath is null)
        {
            return;
        }

        var ini = IniFile.Load(gearboxPath);
        var section = ini.Find("GEARBOX") ?? ini.Find("DRIVETRAIN");
        if (section is null)
        {
            return;
        }

        if (type == GearboxType.CloseRatio)
        {
            var gearCount = 0;
            for (var i = 1; ; i++)
            {
                if (!section.TryGetFloat($"GEAR_{i}", out var ratio))
                {
                    break;
                }

                // Compress the spacing between consecutive ratios toward first gear.
                section.Set($"GEAR_{i}", Format(1.0 + (ratio - 1.0) * 0.80));
                gearCount = i;
            }

            if (gearCount > 0 && section.TryGetFloat("FINAL", out var finalDrive))
            {
                section.Set("FINAL", Format(finalDrive * 0.92));
            }

            ini.Save(gearboxPath);
        }
        else
        {
            // FullyCustomizable: expose final-drive slider ranges in setup.ini for in-game adjustment.
            var count = 0;
            for (var i = 1; ; i++)
            {
                if (!section.TryGetFloat($"GEAR_{i}", out _))
                {
                    break;
                }

                count = i;
            }

            if (section.TryGetFloat("FINAL", out var finalDrive) && finalDrive > 0)
            {
                ApplyGearboxSetup(Path.Combine(cloneDataDir, "setup.ini"), count, finalDrive);
            }
        }
    }

    public static void PatchWeight(string cloneDataDir, int stage)
    {
        var factor = TuningPricing.WeightFactor(stage);
        if (factor >= 1.0)
        {
            return;
        }

        var carPath = Path.Combine(cloneDataDir, "car.ini");
        if (!File.Exists(carPath))
        {
            return;
        }

        var ini = IniFile.Load(carPath);
        if (ini.Find("BASIC") is not { } basic)
        {
            return;
        }

        foreach (var key in basic.Keys.Where(k => k.Contains("MASS", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            if (basic.TryGetFloat(key, out var mass) && mass > 0)
            {
                basic.Set(key, Format(mass * factor));
            }
        }

        ini.Save(carPath);
    }

    public static void PatchTires(string cloneDataDir, TireCompoundLevel level)
    {
        var grip = TuningPricing.TireGripFactor(level);
        if (grip <= 1.0)
        {
            return;
        }

        var tyresPath = Path.Combine(cloneDataDir, "tyres.ini");
        if (!File.Exists(tyresPath))
        {
            return;
        }

        var ini = IniFile.Load(tyresPath);
        foreach (var section in ini.Sections.Where(s => s.Name.StartsWith("COMPOUND", StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var key in new[] { "DX_REF", "DY_REF" })
            {
                if (section.TryGetFloat(key, out var reference) && reference > 0)
                {
                    section.Set(key, Format(reference * grip));
                }
            }
        }

        ini.Save(tyresPath);
    }

    /// <summary>
    /// Applies the in-game adjustable turbo block to a physically-copied setup.ini
    /// (car root copy and data/ copy are both handled by the caller).
    /// </summary>
    public static void PatchRootSetupIni(string cloneRoot, string cloneDataDir, TurboLevel turbo, GearboxType gearbox)
    {
        var setupPath = Path.Combine(cloneRoot, "setup.ini");
        if (!File.Exists(setupPath))
        {
            return;
        }

        var ini = IniFile.Load(setupPath);
        var dirty = false;

        if (turbo != TurboLevel.None)
        {
            // Use the MAX_BOOST actually patched into engine.ini so slider ranges stay consistent.
            double? boost = null;
            var enginePath = Path.Combine(cloneDataDir, "engine.ini");
            if (File.Exists(enginePath))
            {
                var engineIni = IniFile.Load(enginePath);
                if (engineIni.Find("TURBO_0") is { } turboSection && turboSection.TryGetFloat("MAX_BOOST", out var maxBoost))
                {
                    boost = maxBoost;
                }
            }

            boost ??= TurboSpecs.TryGetValue(turbo, out var spec) ? spec.Boost : null;
            if (boost.HasValue)
            {
                ApplyTurboSetup(ini, boost.Value);
                dirty = true;
            }
        }

        if (gearbox == GearboxType.FullyCustomizable)
        {
            double finalDrive = 0;
            var gearCount = 0;
            var gearboxPath = new[] { "gearbox.ini", "drivetrain.ini" }
                .Select(name => Path.Combine(cloneDataDir, name))
                .FirstOrDefault(File.Exists);

            if (gearboxPath is not null)
            {
                var gearboxIni = IniFile.Load(gearboxPath);
                if ((gearboxIni.Find("GEARBOX") ?? gearboxIni.Find("DRIVETRAIN")) is { } section)
                {
                    section.TryGetFloat("FINAL", out finalDrive);
                    for (var i = 1; ; i++)
                    {
                        if (!section.TryGetFloat($"GEAR_{i}", out _))
                        {
                            break;
                        }

                        gearCount = i;
                    }
                }
            }

            ApplyGearboxSetup(ini, gearCount, finalDrive);
            dirty = true;
        }

        if (dirty)
        {
            ini.Save(setupPath);
        }
    }

    /// <summary>
    /// Recomputes peak torque/HP from the patched power.lut and mass from car.ini,
    /// then rewrites specs.bhp/specs.torque/specs.weight in the clone's ui_car.json.
    /// </summary>
    public static (int Bhp, int TorqueNm, int MassKg)? RecomputeSpecs(string cloneDataDir, string cloneUiCarPath)
    {
        int? torqueNm = null;
        int? bhp = null;
        int? massKg = null;

        var powerPath = Path.Combine(cloneDataDir, "power.lut");
        if (File.Exists(powerPath))
        {
            var points = ParsePowerLut(powerPath, out _);
            if (points.Count > 0)
            {
                var peakIndex = 0;
                for (var i = 1; i < points.Count; i++)
                {
                    if (points[i].Y > points[peakIndex].Y)
                    {
                        peakIndex = i;
                    }
                }

                var peak = points[peakIndex];
                torqueNm = (int)Math.Round(peak.Y);
                bhp = (int)Math.Round(peak.X * peak.Y / HpTorqueConstant);
            }
        }

        var carPath = Path.Combine(cloneDataDir, "car.ini");
        if (File.Exists(carPath))
        {
            var ini = IniFile.Load(carPath);
            if (ini.Find("BASIC") is { } basic)
            {
                if (basic.TryGetFloat("TOTALMASS", out var totalMass) && totalMass > 0)
                {
                    massKg = (int)Math.Round(totalMass);
                }
                else
                {
                    foreach (var key in basic.Keys.Where(k => k.Contains("MASS", StringComparison.OrdinalIgnoreCase)))
                    {
                        if (basic.TryGetFloat(key, out var mass) && mass > 100)
                        {
                            massKg = (int)Math.Round(mass);
                            break;
                        }
                    }
                }
            }
        }

        UiCarJson.TryUpdate(
            cloneUiCarPath,
            bhpText: bhp.HasValue ? $"{bhp.Value} bhp" : null,
            torqueText: torqueNm.HasValue ? $"{torqueNm.Value} Nm" : null,
            weightText: massKg.HasValue ? $"{massKg.Value:N0} kg" : null);

        if (!bhp.HasValue && !torqueNm.HasValue && !massKg.HasValue)
        {
            return null;
        }

        return (bhp ?? 0, torqueNm ?? 0, massKg ?? 0);
    }

    private static void PatchPowerLut(string powerPath, double factor)
    {
        var points = ParsePowerLut(powerPath, out var headerTokens);
        if (points.Count == 0)
        {
            return;
        }

        foreach (var point in points)
        {
            point.Y *= factor;
        }

        // Linearly extrapolate one extra RPM point beyond the last entry (values are already scaled).
        if (points.Count >= 2)
        {
            var last = points[^1];
            var previous = points[^2];
            points.Add(new LutPoint(last.X + (last.X - previous.X), last.Y + (last.Y - previous.Y)));
        }

        // Header keeps its original column labels; only the point count is refreshed.
        List<string> header;
        if (headerTokens.Count > 0)
        {
            header = new List<string> { points.Count.ToString(CultureInfo.InvariantCulture) };
            header.AddRange(headerTokens.Skip(1));
        }
        else
        {
            header = new List<string> { points.Count.ToString(CultureInfo.InvariantCulture), "x", "y" };
        }

        var sb = new StringBuilder();
        sb.AppendLine(string.Join(' ', header));
        foreach (var point in points)
        {
            sb.AppendLine($"{Format(point.X)} {Format(point.Y)}");
        }

        File.WriteAllText(powerPath, sb.ToString());
    }

    private static List<LutPoint> ParsePowerLut(string powerPath, out List<string> headerTokens)
    {
        headerTokens = new List<string>();
        var points = new List<LutPoint>();

        foreach (var rawLine in File.ReadAllLines(powerPath))
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var tokens = line.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);

            // AC LUT header line: "N x y" — the column labels are not numeric.
            if (headerTokens.Count == 0 && points.Count == 0
                && (tokens.Length < 2 || !double.TryParse(tokens[1], NumberStyles.Float, CultureInfo.InvariantCulture, out _)))
            {
                headerTokens.AddRange(tokens);
                continue;
            }

            if (tokens.Length >= 2
                && double.TryParse(tokens[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                && double.TryParse(tokens[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
            {
                points.Add(new LutPoint(x, y));
            }
        }

        return points;
    }

    private static void ApplyTurboSetup(string setupPath, double boost)
    {
        if (!File.Exists(setupPath))
        {
            return;
        }

        var ini = IniFile.Load(setupPath);
        ApplyTurboSetup(ini, boost);
        ini.Save(setupPath);
    }

    private static void ApplyTurboSetup(IniFile ini, double boost)
    {
        var section = ini.GetOrCreateSection("TURBO_0");
        section.Set("MIN", Format(Math.Max(0.1, boost * 0.4)));
        section.Set("MAX", Format(boost));
        section.Set("STEP", "0.05");
    }

    private static void ApplyGearboxSetup(string setupPath, int gearCount, double finalDrive)
    {
        if (!File.Exists(setupPath))
        {
            return;
        }

        var ini = IniFile.Load(setupPath);
        ApplyGearboxSetup(ini, gearCount, finalDrive);
        ini.Save(setupPath);
    }

    private static void ApplyGearboxSetup(IniFile ini, int gearCount, double finalDrive)
    {
        var section = ini.GetOrCreateSection("GEARBOX");
        if (gearCount > 0)
        {
            section.Set("NUM_GEARS", gearCount.ToString(CultureInfo.InvariantCulture));
        }

        if (finalDrive > 0)
        {
            section.Set("FINAL_MIN", Format(finalDrive * 0.80));
            section.Set("FINAL_MAX", Format(finalDrive * 1.25));
            section.Set("FINAL_STEP", "0.01");
        }
    }

    internal static string Format(double value) => Math.Round(value, 6).ToString(CultureInfo.InvariantCulture);

    private sealed class LutPoint
    {
        public LutPoint(double x, double y)
        {
            X = x;
            Y = y;
        }

        public double X { get; set; }
        public double Y { get; set; }
    }
}

/// <summary>
/// Order-preserving INI reader/writer for clone data files. Comments are dropped on save;
/// the clone's data/ folder is fully owned by the launcher so that is acceptable.
/// </summary>
internal sealed class IniFile
{
    private readonly List<Section> _sections = new();

    public IReadOnlyList<Section> Sections => _sections;

    public static IniFile Load(string path)
    {
        var ini = new IniFile();
        Section? current = null;

        foreach (var rawLine in ReadAllLinesWithEncodingDetection(path))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#')
            {
                continue;
            }

            if (line[0] == '[' && line.EndsWith(']'))
            {
                current = new Section(line[1..(line.Length - 1)].Trim());
                ini._sections.Add(current);
                continue;
            }

            var separator = line.IndexOf('=');
            if (separator > 0 && current is not null)
            {
                current.Set(line[..separator].Trim(), line[(separator + 1)..].Trim());
            }
        }

        return ini;
    }

    public void Save(string path)
    {
        var sb = new StringBuilder();
        foreach (var section in _sections)
        {
            sb.Append('[').Append(section.Name).Append(']').AppendLine();
            foreach (var (key, value) in section.Keys.Select(k => (k, section.Get(k))))
            {
                sb.Append(key).Append('=').Append(value).AppendLine();
            }

            sb.AppendLine();
        }

        File.WriteAllText(path, sb.ToString());
    }

    public Section? Find(string name)
        => _sections.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

    public Section GetOrCreateSection(string name)
    {
        var existing = Find(name);
        if (existing is not null)
        {
            return existing;
        }

        var section = new Section(name);
        _sections.Add(section);
        return section;
    }

    private static IEnumerable<string> ReadAllLinesWithEncodingDetection(string path)
    {
        var bytes = File.ReadAllBytes(path);
        Encoding encoding;
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            encoding = Encoding.Unicode;
        }
        else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            encoding = Encoding.BigEndianUnicode;
        }
        else
        {
            encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }

        return encoding.GetLines(bytes);
    }

    internal sealed class Section
    {
        private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _order = new();

        public Section(string name)
        {
            Name = name;
        }

        public string Name { get; }
        public IEnumerable<string> Keys => _order;

        public string Get(string key) => _values.TryGetValue(key, out var value) ? value : string.Empty;

        public bool TryGetFloat(string key, out double value)
            => double.TryParse(Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        public void Set(string key, string value)
        {
            if (!_values.ContainsKey(key))
            {
                _order.Add(key);
            }

            _values[key] = value;
        }
    }
}

internal static class EncodingExtensions
{
    public static IEnumerable<string> GetLines(this Encoding encoding, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        using var reader = new StreamReader(stream, encoding);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            yield return line;
        }
    }
}