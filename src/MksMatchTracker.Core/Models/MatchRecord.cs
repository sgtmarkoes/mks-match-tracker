namespace MksMatchTracker.Core.Models;

public enum MatchOutcome
{
    Win,
    Loss
}

public sealed record MatchRecord(
    long Id,
    string MatchKey,
    string? MatchGuid,
    DateTime PlayedAtUtc,
    MatchOutcome Outcome,
    int? PlaylistId,
    string PlaylistName,
    string? PlayerName,
    int LocalTeam,
    int OpponentTeam,
    int WinnerTeamNum,
    int? TeamScore,
    int? OpponentScore,
    bool IsCounted,
    DateTime CreatedAtUtc);

public sealed record DashboardStats(
    int Wins,
    int Losses,
    double WinRate,
    MatchOutcome? CurrentStreakOutcome,
    int CurrentStreakLength,
    int HighestWinStreak)
{
    public int TotalMatches => Wins + Losses;

    public static DashboardStats Empty { get; } = new(0, 0, 0, null, 0, 0);
}
