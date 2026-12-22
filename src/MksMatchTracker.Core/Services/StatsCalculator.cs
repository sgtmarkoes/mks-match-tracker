using MksMatchTracker.Core.Models;

namespace MksMatchTracker.Core.Services;

public static class StatsCalculator
{
    /// <summary>
    /// Computes dashboard statistics from counted matches ordered oldest to newest.
    /// </summary>
    public static DashboardStats Compute(IReadOnlyList<MatchOutcome> chronologicalOutcomes)
    {
        if (chronologicalOutcomes.Count == 0)
        {
            return DashboardStats.Empty;
        }

        int wins = 0;
        int losses = 0;
        int highestWinStreak = 0;
        int currentWinRun = 0;
        int currentRun = 0;
        MatchOutcome? previous = null;

        foreach (MatchOutcome outcome in chronologicalOutcomes)
        {
            if (outcome == MatchOutcome.Win)
            {
                wins++;
                currentWinRun++;
                if (currentWinRun > highestWinStreak)
                {
                    highestWinStreak = currentWinRun;
                }
            }
            else
            {
                losses++;
                currentWinRun = 0;
            }

            if (previous == outcome)
            {
                currentRun++;
            }
            else
            {
                currentRun = 1;
                previous = outcome;
            }
        }

        int total = wins + losses;
        double winRate = total == 0 ? 0 : wins * 100.0 / total;

        return new DashboardStats(
            Wins: wins,
            Losses: losses,
            WinRate: winRate,
            CurrentStreakOutcome: previous,
            CurrentStreakLength: currentRun,
            HighestWinStreak: highestWinStreak);
    }
}
