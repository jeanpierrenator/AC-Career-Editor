using AcCareerCore.Models;

namespace AcCareerCore.Services;

/// <summary>
/// Computes deterministic career credit payouts from either fixed championship race payouts
/// or the legacy dynamic race formula.
/// </summary>
public class RewardCalculator
{
    public int EstimateFirstPlacePurse(int laps, int aiCount, int aiLevel)
    {
        var clampedLaps = Math.Clamp(laps, 1, 99);
        var clampedAiCount = Math.Clamp(aiCount, 0, 19);
        var clampedAiLevel = Math.Clamp(aiLevel, 50, 100);

        if (clampedAiCount == 0)
        {
            return RoundTo50(clampedLaps * 400.0);
        }

        const double basePurse = 2_000.0;
        var lapMultiplier = Math.Min(1.0 + (clampedLaps - 1) * 0.25, 6.0);
        var gridMultiplier = 1.0 + clampedAiCount * 0.08;
        var levelMultiplier = 0.6 + (clampedAiLevel - 50) * 0.02;

        return RoundTo50(basePurse * lapMultiplier * gridMultiplier * levelMultiplier);
    }

    public RacePayoutConfig BuildDefaultPayouts(int laps, int aiCount, int aiLevel)
    {
        var first = EstimateFirstPlacePurse(laps, aiCount, aiLevel);
        return new RacePayoutConfig
        {
            First = first,
            Second = RoundTo50(first * 0.65),
            Third = RoundTo50(first * 0.45),
            Fourth = RoundTo50(first * 0.30),
            Fifth = RoundTo50(first * 0.20),
            Other = Math.Max(250, RoundTo50(first * 0.10)),
            FastestLapBonus = Math.Max(250, RoundTo50(first * 0.15))
        };
    }

    public RewardBreakdown CalculateFromPayouts(
        RacePayoutConfig payouts,
        int position,
        int totalDrivers,
        int lapsCompleted,
        bool achievedFastestLap)
    {
        if (lapsCompleted <= 0)
        {
            return new RewardBreakdown(
                0, 0, 0, 0, false, false,
                "No completed laps recorded — no prize money awarded.");
        }

        var positionCredits = Math.Max(0, payouts.GetForPosition(position));
        var fastestLapBonus = achievedFastestLap ? Math.Max(0, payouts.FastestLapBonus) : 0;
        var total = positionCredits + fastestLapBonus;
        var bonusText = fastestLapBonus > 0 ? $" + {fastestLapBonus:N0} Cr fastest lap" : string.Empty;
        var summary = $"P{position}/{totalDrivers}: {positionCredits:N0} Cr{bonusText} = +{total:N0} Cr";

        return new RewardBreakdown(
            BasePurse: payouts.First,
            PositionCredits: positionCredits,
            FastestLapBonus: fastestLapBonus,
            TotalCredits: total,
            HasCompletedLap: true,
            AchievedFastestLap: achievedFastestLap,
            Summary: summary);
    }

    public RewardBreakdown CalculateDynamic(
        int configuredLaps,
        int aiCount,
        int aiLevel,
        int position,
        int totalDrivers,
        int lapsCompleted,
        bool achievedFastestLap)
    {
        if (lapsCompleted <= 0)
        {
            return new RewardBreakdown(
                0, 0, 0, 0, false, false,
                "No completed laps recorded — no prize money awarded.");
        }

        var effectiveLaps = Math.Min(Math.Clamp(configuredLaps, 1, 99), lapsCompleted);
        var basePurse = EstimateFirstPlacePurse(effectiveLaps, aiCount, aiLevel);

        if (aiCount <= 0 || totalDrivers <= 1)
        {
            return new RewardBreakdown(
                basePurse, basePurse, 0, basePurse, true, false,
                $"Solo session ({lapsCompleted} lap(s)): +{basePurse:N0} Cr");
        }

        var positionCredits = Math.Max(250, RoundTo50(basePurse * GetPositionShare(position)));
        var fastestLapBonus = achievedFastestLap ? Math.Max(250, RoundTo50(basePurse * 0.15)) : 0;
        var totalCredits = positionCredits + fastestLapBonus;
        var bonusText = achievedFastestLap ? $" + {fastestLapBonus:N0} Cr fastest lap" : string.Empty;
        var summary = $"P{position}/{totalDrivers}: {positionCredits:N0} Cr{bonusText} = +{totalCredits:N0} Cr";

        return new RewardBreakdown(
            basePurse, positionCredits, fastestLapBonus, totalCredits, true, achievedFastestLap, summary);
    }

    /// <summary>
    /// Standard championship points table (F1-inspired top-10 points).
    /// </summary>
    public static int GetChampionshipPoints(int position) => position switch
    {
        1 => 25,
        2 => 18,
        3 => 15,
        4 => 12,
        5 => 10,
        6 => 8,
        7 => 6,
        8 => 4,
        9 => 2,
        10 => 1,
        _ => 0
    };

    private static double GetPositionShare(int position) => position switch
    {
        1 => 1.00,
        2 => 0.65,
        3 => 0.45,
        4 => 0.30,
        5 => 0.20,
        _ => Math.Max(0.10, 0.20 - (position - 5) * 0.02)
    };

    private static int RoundTo50(double value)
    {
        return (int)(Math.Round(value / 50.0) * 50);
    }
}
