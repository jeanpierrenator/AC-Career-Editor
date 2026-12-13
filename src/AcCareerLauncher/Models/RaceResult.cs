namespace AcCareerLauncher.Models;

/// <summary>
/// Parsed summary of a completed Assetto Corsa session from Documents/Assetto Corsa/out/race_out.json.
/// </summary>
public class RaceResult
{
    public string TrackId { get; init; } = string.Empty;
    public string SessionName { get; init; } = string.Empty;
    public int SessionType { get; init; }
    public string RawRaceResultInfo { get; init; } = string.Empty;
    public IReadOnlyList<DriverResult> Standings { get; init; } = Array.Empty<DriverResult>();

    public DriverResult? PlayerResult => Standings.FirstOrDefault(s => s.IsPlayer);
}

public class DriverResult
{
    public int Position { get; init; }
    public int CarIndex { get; init; }
    public string DriverName { get; init; } = string.Empty;
    public string CarId { get; init; } = string.Empty;
    public string SkinId { get; init; } = string.Empty;
    public int LapsCompleted { get; init; }
    public int? BestLapMs { get; init; }
    public int? TotalTimeMs { get; init; }
    public bool IsPlayer => CarIndex == 0;
}
