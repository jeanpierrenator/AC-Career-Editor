namespace AcCareerCore.Models;

/// <summary>
/// Persisted tuning configuration for an owned car (stored in OwnedCar.Tuning inside the career save).
/// Null on an OwnedCar means the car is untuned and races with its stock folder.
/// </summary>
public class TunedCarState
{
    public string BaseCarId { get; set; } = string.Empty;
    public string CloneCarId { get; set; } = string.Empty;
    public int EngineStage { get; set; }
    public TurboLevel Turbo { get; set; }
    public GearboxType Gearbox { get; set; }
    public int WeightReductionStage { get; set; }
    public TireCompoundLevel Tires { get; set; }
    public DateTime LastAppliedUtc { get; set; } = DateTime.UtcNow;
}

public enum TurboLevel
{
    None,
    Street,
    Sport,
    Race
}

public enum GearboxType
{
    Stock,
    CloseRatio,
    FullyCustomizable
}

public enum TireCompoundLevel
{
    Stock,
    Street,
    SemiSlick,
    Slick
}

/// <summary>
/// Single source of truth for tuning credit costs and performance factors,
/// used by both the garage UI display and the charge/patch logic.
/// </summary>
public static class TuningPricing
{
    public const int MaxEngineStage = 3;
    public const int MaxWeightReductionStage = 3;

    // Cumulative power bonus per engine stage (applied to torque curve).
    private static readonly double[] EnginePowerFactors = { 1.0, 1.10, 1.22, 1.35 };

    // Rev limiter increase per engine stage.
    private static readonly double[] LimiterFactors = { 1.0, 1.03, 1.07, 1.10 };

    // Total mass multiplier per weight reduction stage.
    private static readonly double[] WeightFactors = { 1.0, 0.95, 0.90, 0.84 };

    // Grip reference multiplier applied to tyre DX_REF/DY_REF per compound level.
    private static readonly double[] TireGripFactors = { 1.0, 1.02, 1.06, 1.10 };

    public static double EnginePowerFactor(int stage) => EnginePowerFactors[Math.Clamp(stage, 0, MaxEngineStage)];
    public static double LimiterFactor(int stage) => LimiterFactors[Math.Clamp(stage, 0, MaxEngineStage)];
    public static double WeightFactor(int stage) => WeightFactors[Math.Clamp(stage, 0, MaxWeightReductionStage)];
    public static double TireGripFactor(TireCompoundLevel level) => TireGripFactors[Math.Clamp((int)level, 0, TireGripFactors.Length - 1)];

    public static int EngineStageCost(int carPrice, int stage)
        => RoundTo500(carPrice * 0.15) * Math.Clamp(stage, 0, MaxEngineStage);

    public static int TurboCost(TurboLevel level) => level switch
    {
        TurboLevel.Street => 6_000,
        TurboLevel.Sport => 12_000,
        TurboLevel.Race => 20_000,
        _ => 0
    };

    public static int GearboxCost(GearboxType type) => type switch
    {
        GearboxType.CloseRatio => 7_500,
        GearboxType.FullyCustomizable => 15_000,
        _ => 0
    };

    public static int WeightStageCost(int carPrice, int stage)
        => RoundTo500(carPrice * 0.10) * Math.Clamp(stage, 0, MaxWeightReductionStage);

    public static int TireCost(TireCompoundLevel level) => level switch
    {
        TireCompoundLevel.Street => 3_000,
        TireCompoundLevel.SemiSlick => 6_000,
        TireCompoundLevel.Slick => 10_000,
        _ => 0
    };

    public static int TotalCost(int carPrice, TunedCarState? state)
    {
        if (state is null)
        {
            return 0;
        }

        return EngineStageCost(carPrice, state.EngineStage)
             + TurboCost(state.Turbo)
             + GearboxCost(state.Gearbox)
             + WeightStageCost(carPrice, state.WeightReductionStage)
             + TireCost(state.Tires);
    }

    private static int RoundTo500(double value) => (int)(Math.Round(value / 500.0) * 500);
}