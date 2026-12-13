namespace AcCareerLauncher.Models;

/// <summary>
/// Everything needed to build a race session: player car/skin, track/layout, weather, laps, and AI grid.
/// </summary>
public class TestRaceConfig
{
    public required string CarId { get; init; }
    public required string SkinId { get; init; }
    public required string TrackId { get; init; }
    public required string TrackConfigId { get; init; }
    public string WeatherId { get; init; } = "3_clear";
    public int Laps { get; init; } = 2;
    public int AiCount { get; init; } = 3;
    public int AiLevel { get; init; } = 90;
    public int StartingPosition { get; init; } = 1;
    public string DriverName { get; init; } = "Player";
    public string SessionName { get; init; } = "Test Race";
    public IReadOnlyList<string> AvailableSkins { get; init; } = Array.Empty<string>();
}