namespace AcCareerCore.Services;

/// <summary>
/// Converts between human-readable 24-hour time strings ("HH:mm") and Assetto Corsa's SUN_ANGLE (-80..80).
/// In AC, SUN_ANGLE=0 is 13:00 (solar noon), with 16 degrees per hour covering 08:00 (-80) to 18:00 (+80).
/// </summary>
public static class TimeOfDayHelper
{
    public static readonly IReadOnlyList<string> Presets = new[]
    {
        "08:00", "09:00", "10:00", "11:00", "12:00",
        "13:00", "14:00", "15:00", "16:00", "17:00", "18:00"
    };

    public static int ToSunAngle(string? timeOfDay, int? explicitSunAngle = null)
    {
        if (explicitSunAngle.HasValue)
        {
            return Math.Clamp(explicitSunAngle.Value, -80, 80);
        }

        if (TryParseHours(timeOfDay, out var totalHours))
        {
            var angle = (int)Math.Round((totalHours - 13.0) * 16.0);
            return Math.Clamp(angle, -80, 80);
        }

        return 16; // 14:00 default
    }

    public static bool TryParseHours(string? timeOfDay, out double totalHours)
    {
        totalHours = 14.0;
        if (string.IsNullOrWhiteSpace(timeOfDay))
        {
            return false;
        }

        var parts = timeOfDay.Trim().Split(':');
        if (parts.Length is < 1 or > 2)
        {
            return false;
        }

        if (!int.TryParse(parts[0], out var hours) || hours is < 0 or > 23)
        {
            return false;
        }

        var minutes = 0;
        if (parts.Length == 2 && (!int.TryParse(parts[1], out minutes) || minutes is < 0 or > 59))
        {
            return false;
        }

        totalHours = hours + minutes / 60.0;
        return true;
    }
}
