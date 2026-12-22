using MksMatchTracker.Core.Models;
using MksMatchTracker.Core.Services;
using Xunit;

namespace MksMatchTracker.Tests;

public sealed class StatsCalculatorTests
{
    [Fact]
    public void Empty_History_Returns_Zero_Statistics()
    {
        DashboardStats stats = StatsCalculator.Compute(Array.Empty<MatchOutcome>());

        Assert.Equal(0, stats.Wins);
        Assert.Equal(0, stats.Losses);
        Assert.Equal(0, stats.WinRate);
        Assert.Null(stats.CurrentStreakOutcome);
        Assert.Equal(0, stats.CurrentStreakLength);
        Assert.Equal(0, stats.HighestWinStreak);
    }

    [Fact]
    public void Computes_Wins_Losses_WinRate_And_Streaks()
    {
        MatchOutcome[] outcomes =
        {
            MatchOutcome.Win, MatchOutcome.Win, MatchOutcome.Loss,
            MatchOutcome.Win, MatchOutcome.Win, MatchOutcome.Win,
            MatchOutcome.Loss, MatchOutcome.Win
        };

        DashboardStats stats = StatsCalculator.Compute(outcomes);

        Assert.Equal(6, stats.Wins);
        Assert.Equal(2, stats.Losses);
        Assert.Equal(75.0, stats.WinRate, 6);
        Assert.Equal(MatchOutcome.Win, stats.CurrentStreakOutcome);
        Assert.Equal(1, stats.CurrentStreakLength);
        Assert.Equal(3, stats.HighestWinStreak);
    }

    [Fact]
    public void Tracks_Current_Losing_Streak()
    {
        DashboardStats stats = StatsCalculator.Compute(new[]
        {
            MatchOutcome.Win, MatchOutcome.Loss, MatchOutcome.Loss, MatchOutcome.Loss
        });

        Assert.Equal(1, stats.Wins);
        Assert.Equal(3, stats.Losses);
        Assert.Equal(25.0, stats.WinRate, 6);
        Assert.Equal(MatchOutcome.Loss, stats.CurrentStreakOutcome);
        Assert.Equal(3, stats.CurrentStreakLength);
        Assert.Equal(1, stats.HighestWinStreak);
    }

    [Fact]
    public void All_Wins_Reports_Full_Win_Rate_And_Streak()
    {
        DashboardStats stats = StatsCalculator.Compute(new[]
        {
            MatchOutcome.Win, MatchOutcome.Win, MatchOutcome.Win, MatchOutcome.Win
        });

        Assert.Equal(4, stats.Wins);
        Assert.Equal(0, stats.Losses);
        Assert.Equal(100.0, stats.WinRate, 6);
        Assert.Equal(MatchOutcome.Win, stats.CurrentStreakOutcome);
        Assert.Equal(4, stats.CurrentStreakLength);
        Assert.Equal(4, stats.HighestWinStreak);
    }

    [Fact]
    public void All_Losses_Reports_Zero_Winning_Streak()
    {
        DashboardStats stats = StatsCalculator.Compute(new[] { MatchOutcome.Loss, MatchOutcome.Loss });

        Assert.Equal(0, stats.Wins);
        Assert.Equal(2, stats.Losses);
        Assert.Equal(0.0, stats.WinRate, 6);
        Assert.Equal(MatchOutcome.Loss, stats.CurrentStreakOutcome);
        Assert.Equal(2, stats.CurrentStreakLength);
        Assert.Equal(0, stats.HighestWinStreak);
    }
}
