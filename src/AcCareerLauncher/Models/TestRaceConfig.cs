namespace AcCareerLauncher.Models;

/// <summary>
/// Everything needed to build a race session: player car/skin, track/layout, weather, lighting,
/// temperature, wind, track grip, laps, and AI grid.
/// </summary>
public class TestRaceConfig
{
    public required string CarId { get; init; }
    /// <summary>
    /// Base (stock) car id to record in career history when CarId points at a tuning clone.
    /// Null means CarId itself is the recorded car.
    /// </summary>
    public string? RecordedCarId { get; init; }
    public required string SkinId { get; init; }
    public required string TrackId { get; init; }
    public required string TrackConfigId { get; init; }
    public string WeatherId { get; init; } = "3_clear";
    public int Laps { get; init; } = 2;
    public int AiCount { get; init; } = 3;
    public int AiLevel { get; init; } = 90;
    public int AiAggression { get; init; } = 0;
    public int StartingPosition { get; init; } = 1;
    public string DriverName { get; init; } = "Player";
    public string SessionName { get; init; } = "Test Race";
    public int SunAngle { get; init; } = 16;
    public double TimeMultiplier { get; init; } = 1.0;
    public int AmbientTempC { get; init; } = 20;
    public int RoadTempC { get; init; } = 26;
    public int WindSpeedMinKmh { get; init; } = 0;
    public int WindSpeedMaxKmh { get; init; } = 0;
    public int WindDirectionDeg { get; init; } = 0;
    public int TrackGripPercent { get; init; } = 98;
    public IReadOnlyList<string> AvailableSkins { get; init; } = Array.Empty<string>();
    public IReadOnlyList<AiOpponentSlot> AiOpponents { get; init; } = Array.Empty<AiOpponentSlot>();

    /// <summary>Car id used for career persistence (ownership, history, eligibility).</summary>
    public string EffectiveCarId => string.IsNullOrWhiteSpace(RecordedCarId) ? CarId : RecordedCarId!;
}

public sealed record AiOpponentSlot(string CarId, string SkinId, string DriverName);