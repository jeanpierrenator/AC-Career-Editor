using AcCareerLauncher.Models;

namespace AcCareerLauncher.Services;

/// <summary>
/// Computes deterministic career credit payouts based on race distance, grid size, AI level, and finishing position.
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

    public RewardBreakdown Calculate(TestRaceConfig config, RaceResult result)
    {
        var player = result.PlayerResult;
        if (player is null || player.LapsCompleted <= 0)
        {
            return new RewardBreakdown(
                BasePurse: 0,
                PositionCredits: 0,
                FastestLapBonus: 0,
                TotalCredits: 0,
                HasCompletedLap: false,
                AchievedFastestLap: false,
                Summary: "No completed laps recorded — no prize money awarded.");
        }

        var effectiveLaps = Math.Min(Math.Clamp(config.Laps, 1, 99), player.LapsCompleted);
        var basePurse = EstimateFirstPlacePurse(effectiveLaps, config.AiCount, config.AiLevel);

        if (config.AiCount <= 0 || result.Standings.Count <= 1)
        {
            return new RewardBreakdown(
                BasePurse: basePurse,
                PositionCredits: basePurse,
                FastestLapBonus: 0,
                TotalCredits: basePurse,
                HasCompletedLap: true,
                AchievedFastestLap: false,
                Summary: $"Solo session ({player.LapsCompleted} lap(s)): +{basePurse:N0} Cr");
        }

        var positionShare = GetPositionShare(player.Position);
        var positionCredits = Math.Max(250, RoundTo50(basePurse * positionShare));

        var fastestLapBonus = 0;
        var achievedFastestLap = IsFastestValidLap(player, result.Standings);
        if (achievedFastestLap)
        {
            fastestLapBonus = Math.Max(250, RoundTo50(basePurse * 0.15));
        }

        var totalCredits = positionCredits + fastestLapBonus;
        var bonusText = achievedFastestLap ? $" + {fastestLapBonus:N0} Cr fastest lap" : string.Empty;
        var summary = $"P{player.Position}/{result.Standings.Count}: {positionCredits:N0} Cr{bonusText} = +{totalCredits:N0} Cr";

        return new RewardBreakdown(
            BasePurse: basePurse,
            PositionCredits: positionCredits,
            FastestLapBonus: fastestLapBonus,
            TotalCredits: totalCredits,
            HasCompletedLap: true,
            AchievedFastestLap: achievedFastestLap,
            Summary: summary);
    }

    private static double GetPositionShare(int position)
    {
        return position switch
        {
            1 => 1.00,
            2 => 0.65,
            3 => 0.45,
            4 => 0.30,
            5 => 0.20,
            _ => Math.Max(0.10, 0.20 - (position - 5) * 0.02)
        };
    }

    private static bool IsFastestValidLap(DriverResult player, IReadOnlyList<DriverResult> standings)
    {
        if (player.BestLapMs is null or <= 0)
        {
            return false;
        }

        var sessionBest = standings
            .Where(s => s.BestLapMs is > 0)
            .Min(s => s.BestLapMs);

        return sessionBest.HasValue && player.BestLapMs.Value == sessionBest.Value;
    }

    private static int RoundTo50(double value)
    {
        return (int)(Math.Round(value / 50.0) * 50);
    }
}
