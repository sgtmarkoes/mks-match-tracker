using System.Text.Json;
using MksMatchTracker.Core.Models;
using MksMatchTracker.Core.Services;
using Xunit;

namespace MksMatchTracker.Tests;

internal sealed class TempDirectory : IDisposable
{
    public string Path { get; }

    public TempDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "MksMatchTrackerTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch
        {
            // Best-effort cleanup for temp test data.
        }
    }
}

internal sealed class TrackerHarness : IDisposable
{
    public TempDirectory Temp { get; } = new();
    public MatchRepository Repository { get; }
    public SettingsService Settings { get; }
    public MatchTracker Tracker { get; }
    public List<MatchRecord> Recorded { get; } = new();
    public List<string> Skipped { get; } = new();

    public TrackerHarness()
    {
        Repository = new MatchRepository(System.IO.Path.Combine(Temp.Path, "matches.db"));
        Repository.Initialize();
        Settings = new SettingsService(System.IO.Path.Combine(Temp.Path, "settings.json"));
        Tracker = new MatchTracker(Repository, Settings);
        Tracker.MatchRecorded += record => Recorded.Add(record);
        Tracker.MatchSkipped += reason => Skipped.Add(reason);
    }

    public void Send(string eventName, object? data = null)
    {
        var envelope = new Dictionary<string, object?>
        {
            ["Event"] = eventName,
            ["Data"] = data ?? new { }
        };
        SendRaw(JsonSerializer.Serialize(envelope));
    }

    public void SendRaw(string json)
    {
        StatsEvent? statsEvent = StatsEventParser.Parse(json);
        Assert.NotNull(statsEvent);
        Tracker.HandleEvent(statsEvent!);
    }

    public void Dispose()
    {
        Temp.Dispose();
    }
}

internal static class TestData
{
    public const string GuidA = "ABC123";
    public const string GuidB = "DEF456";
    public const string LocalPrimaryId = "Steam|76561198000000000|0";

    public static object LocalPlayer(int team = 0, int shortcut = 1, string primaryId = LocalPrimaryId, string name = "LocalPlayer") =>
        new { Name = name, TeamNum = team, Shortcut = shortcut, PrimaryId = primaryId };

    public static object OtherPlayer(int team = 1, int shortcut = 2, string primaryId = "Epic|other|0", string name = "Opponent") =>
        new { Name = name, TeamNum = team, Shortcut = shortcut, PrimaryId = primaryId };

    public static object Teammate(int team = 0, int shortcut = 3, string primaryId = "Steam|teammate|0", string name = "Teammate") =>
        new { Name = name, TeamNum = team, Shortcut = shortcut, PrimaryId = primaryId };

    public static object Target(string name, int team, int shortcut) =>
        new { Name = name, TeamNum = team, Shortcut = shortcut };

    public static object Update(
        string guid,
        object[] players,
        int blueScore,
        int orangeScore,
        int? playlistId = 11,
        bool bReplay = false,
        bool bHasTarget = true,
        object? target = null,
        bool includeTeams = true) =>
        new
        {
            MatchGuid = guid,
            Players = players,
            Game = new
            {
                Teams = includeTeams
                    ? new[]
                    {
                        new { TeamNum = 0, Score = blueScore },
                        new { TeamNum = 1, Score = orangeScore }
                    }
                    : null,
                PlaylistId = playlistId,
                bReplay,
                bHasTarget,
                Target = target
            }
        };

    public static MatchRecord Record(
        string matchKey,
        MatchOutcome outcome,
        DateTime playedAtUtc,
        bool isCounted = true,
        int? playlistId = 11,
        string playlistName = "Ranked Doubles (2v2)",
        int? teamScore = 3,
        int? opponentScore = 1)
    {
        return new MatchRecord(
            Id: 0,
            MatchKey: matchKey,
            MatchGuid: matchKey.StartsWith("guid:", StringComparison.Ordinal) ? matchKey[5..] : null,
            PlayedAtUtc: playedAtUtc,
            Outcome: outcome,
            PlaylistId: playlistId,
            PlaylistName: playlistName,
            PlayerName: "LocalPlayer",
            LocalTeam: 0,
            OpponentTeam: 1,
            WinnerTeamNum: outcome == MatchOutcome.Win ? 0 : 1,
            TeamScore: teamScore,
            OpponentScore: opponentScore,
            IsCounted: isCounted,
            CreatedAtUtc: playedAtUtc);
    }
}
