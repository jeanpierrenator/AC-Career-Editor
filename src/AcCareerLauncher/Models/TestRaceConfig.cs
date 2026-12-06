namespace AcCareerLauncher.Models;

/// <summary>
/// Everything needed to build a minimal test race: one car, one track layout, a lap count.
/// </summary>
public class TestRaceConfig
{
    public required string CarId { get; init; }
    public required string SkinId { get; init; }
    public required string TrackId { get; init; }
    public required string TrackConfigId { get; init; }
    public int Laps { get; init; } = 2;
}