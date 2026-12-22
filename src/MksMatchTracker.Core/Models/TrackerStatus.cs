namespace MksMatchTracker.Core.Models;

public sealed record TrackerStatus(
    bool IsMatchActive,
    bool IsReplaySession,
    string PlaylistName,
    int? LocalScore,
    int? OpponentScore,
    string? LocalPlayerName,
    string? MatchGuid)
{
    public static TrackerStatus Idle { get; } = new(false, false, "Unknown", null, null, null, null);
}
