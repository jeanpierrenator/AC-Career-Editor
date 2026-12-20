using System.Globalization;

namespace AcCareerLauncher.Services;

public readonly record struct ConditionDisplayInfo(string Icon, string Label);

/// <summary>
/// Maps Assetto Corsa weather preset IDs and 24h time-of-day strings to visual icons and readable labels.
/// </summary>
public static class WeatherAndTimeIconHelper
{
    public static ConditionDisplayInfo GetWeatherDisplay(string? weatherId)
    {
        if (string.IsNullOrWhiteSpace(weatherId))
        {
            return new ConditionDisplayInfo("☀", "Clear");
        }

        var lower = weatherId.Trim().ToLowerInvariant();
        if (lower.Contains("thunder") || lower.Contains("storm"))
        {
            return new ConditionDisplayInfo("⛈", FormatWeatherLabel(weatherId));
        }

        if (lower.Contains("rain") || lower.Contains("drizzle") || lower.Contains("wet"))
        {
            return new ConditionDisplayInfo("🌧", FormatWeatherLabel(weatherId));
        }

        if (lower.Contains("fog") || lower.Contains("mist") || lower.Contains("haze"))
        {
            return new ConditionDisplayInfo("🌫", FormatWeatherLabel(weatherId));
        }

        if (lower.Contains("heavy_clouds") || lower.Contains("overcast"))
        {
            return new ConditionDisplayInfo("☁", FormatWeatherLabel(weatherId));
        }

        if (lower.Contains("mid_clouds") || lower.Contains("scattered") || lower.Contains("broken"))
        {
            return new ConditionDisplayInfo("⛅", FormatWeatherLabel(weatherId));
        }

        if (lower.Contains("light_clouds") || lower.Contains("few") || lower.Contains("mid_clear"))
        {
            return new ConditionDisplayInfo("🌤", FormatWeatherLabel(weatherId));
        }

        if (lower.Contains("clear") || lower.Contains("sun"))
        {
            return new ConditionDisplayInfo("☀", FormatWeatherLabel(weatherId));
        }

        return new ConditionDisplayInfo("🌤", FormatWeatherLabel(weatherId));
    }

    public static ConditionDisplayInfo GetTimeOfDayDisplay(string? timeOfDay)
    {
        if (string.IsNullOrWhiteSpace(timeOfDay))
        {
            return new ConditionDisplayInfo("☀", "14:00");
        }

        var trimmed = timeOfDay.Trim();
        if (!TimeSpan.TryParseExact(trimmed, new[] { "h\\:mm", "hh\\:mm" }, CultureInfo.InvariantCulture, out var ts))
        {
            return new ConditionDisplayInfo("🕒", trimmed);
        }

        var hours = ts.TotalHours;
        var icon = hours switch
        {
            < 6.0 or >= 20.5 => "🌙",
            < 8.5 => "🌅",
            < 17.0 => "☀",
            < 20.5 => "🌇",
            _ => "☀"
        };

        return new ConditionDisplayInfo(icon, trimmed);
    }

    private static string FormatWeatherLabel(string weatherId)
    {
        var cleaned = weatherId.Trim();
        var underscoreIdx = cleaned.IndexOf('_');
        if (underscoreIdx > 0 && int.TryParse(cleaned[..underscoreIdx], out _))
        {
            cleaned = cleaned[(underscoreIdx + 1)..];
        }

        cleaned = cleaned.Replace('_', ' ').Trim();
        return string.IsNullOrEmpty(cleaned)
            ? weatherId
            : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(cleaned);
    }
}
