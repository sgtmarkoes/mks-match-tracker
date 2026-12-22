using MksMatchTracker.Core.Models;
using MksMatchTracker.Core.Services;
using Xunit;

namespace MksMatchTracker.Tests;

public sealed class MatchTrackerTests
{
    [Fact]
    public void Win_Is_Recorded_With_Playlist_And_Score()
    {
        using var h = new TrackerHarness();
        h.Send("MatchCreated", new { MatchGuid = TestData.GuidA });
        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            new[] { TestData.LocalPlayer(0), TestData.OtherPlayer(1) },
            blueScore: 3,
            orangeScore: 1,
            playlistId: 11,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = 0 });

        MatchRecord match = Assert.Single(h.Repository.GetMatches());
        Assert.Equal(MatchOutcome.Win, match.Outcome);
        Assert.Equal("Ranked Doubles (2v2)", match.PlaylistName);
        Assert.Equal(11, match.PlaylistId);
        Assert.Equal(3, match.TeamScore);
        Assert.Equal(1, match.OpponentScore);
        Assert.Equal(0, match.LocalTeam);
        Assert.Equal(1, match.OpponentTeam);
        Assert.Equal(0, match.WinnerTeamNum);
        Assert.Equal("LocalPlayer", match.PlayerName);
        Assert.Equal(TestData.GuidA, match.MatchGuid);
        Assert.True(match.IsCounted);
        Assert.Single(h.Recorded);
        Assert.Empty(h.Skipped);
        Assert.False(h.Tracker.Status.IsMatchActive);
    }

    [Fact]
    public void Loss_Is_Recorded_When_Local_Team_Loses()
    {
        using var h = new TrackerHarness();
        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            new[] { TestData.OtherPlayer(0), TestData.LocalPlayer(1) },
            blueScore: 2,
            orangeScore: 1,
            target: TestData.Target("LocalPlayer", 1, 1)));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = 0 });

        MatchRecord match = Assert.Single(h.Repository.GetMatches());
        Assert.Equal(MatchOutcome.Loss, match.Outcome);
        Assert.Equal(1, match.TeamScore);
        Assert.Equal(2, match.OpponentScore);
        Assert.Equal(1, match.LocalTeam);
        Assert.Equal(0, match.OpponentTeam);
        Assert.Equal(0, match.WinnerTeamNum);
    }

    [Fact]
    public void Orange_Win_Is_Recorded_For_Local_Team_One()
    {
        using var h = new TrackerHarness();
        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            new[] { TestData.OtherPlayer(0), TestData.LocalPlayer(1) },
            blueScore: 1,
            orangeScore: 3,
            target: TestData.Target("LocalPlayer", 1, 1)));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = 1 });

        MatchRecord match = Assert.Single(h.Repository.GetMatches());
        Assert.Equal(MatchOutcome.Win, match.Outcome);
        Assert.Equal(3, match.TeamScore);
        Assert.Equal(1, match.OpponentScore);
        Assert.Equal(1, match.LocalTeam);
    }

    [Fact]
    public void Duplicate_MatchEnded_Is_Ignored()
    {
        using var h = new TrackerHarness();
        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            new[] { TestData.LocalPlayer(0), TestData.OtherPlayer(1) },
            3,
            1,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = 0 });
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = 0 });

        Assert.Single(h.Repository.GetMatches());
        Assert.Single(h.Recorded);
        Assert.NotEmpty(h.Skipped);
    }

    [Fact]
    public void No_Contest_Is_Not_Recorded_As_A_Loss()
    {
        using var h = new TrackerHarness();
        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            new[] { TestData.LocalPlayer(0), TestData.OtherPlayer(1) },
            3,
            1,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = -1 });

        Assert.Empty(h.Repository.GetMatches());
        Assert.Empty(h.Recorded);
        Assert.Contains(h.Skipped, reason => reason.Contains("no contest", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Missing_Winner_Is_Not_Recorded()
    {
        using var h = new TrackerHarness();
        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            new[] { TestData.LocalPlayer(0), TestData.OtherPlayer(1) },
            3,
            1,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA });

        Assert.Empty(h.Repository.GetMatches());
        Assert.Contains(h.Skipped, reason => reason.Contains("no contest", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Missing_Local_Player_Is_Not_Recorded()
    {
        using var h = new TrackerHarness();
        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            new[] { TestData.Teammate(0), TestData.OtherPlayer(1) },
            3,
            1,
            bHasTarget: false));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = 0 });

        Assert.Empty(h.Repository.GetMatches());
        Assert.Empty(h.Recorded);
        Assert.Contains(h.Skipped, reason => reason.Contains("local player", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Incomplete_Match_Is_Not_Recorded()
    {
        using var h = new TrackerHarness();
        h.Send("MatchCreated", new { MatchGuid = TestData.GuidA });
        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            new[] { TestData.LocalPlayer(0), TestData.OtherPlayer(1) },
            3,
            1,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("MatchDestroyed", new { MatchGuid = TestData.GuidA });

        Assert.Empty(h.Repository.GetMatches());
        Assert.False(h.Tracker.Status.IsMatchActive);
    }

    [Fact]
    public void Replay_Playback_Is_Not_Recorded()
    {
        using var h = new TrackerHarness();
        h.Send("ReplayCreated", new { MatchGuid = "REPLAY1", FileName = "replay.replay" });
        h.Send("UpdateState", TestData.Update(
            "REPLAY1",
            new[] { TestData.LocalPlayer(0), TestData.OtherPlayer(1) },
            3,
            1,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("MatchEnded", new { MatchGuid = "REPLAY1", WinnerTeamNum = 0 });

        Assert.Empty(h.Repository.GetMatches());
        Assert.True(h.Tracker.Status.IsReplaySession);
        Assert.False(h.Tracker.Status.IsMatchActive);

        h.Send("MatchDestroyed", new { MatchGuid = "REPLAY1" });
        Assert.False(h.Tracker.Status.IsReplaySession);
    }

    [Fact]
    public void Target_Change_Mid_Match_Does_Not_Switch_Local_Player()
    {
        using var h = new TrackerHarness();
        object[] players = { TestData.LocalPlayer(0), TestData.OtherPlayer(1) };

        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            players,
            1,
            0,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            players,
            1,
            0,
            target: TestData.Target("Opponent", 1, 2)));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = 0 });

        MatchRecord match = Assert.Single(h.Repository.GetMatches());
        Assert.Equal(MatchOutcome.Win, match.Outcome);
        Assert.Equal(0, match.LocalTeam);
        Assert.Equal("LocalPlayer", match.PlayerName);
    }

    [Fact]
    public void Known_PrimaryId_Identifies_Local_Player_When_Target_Points_Elsewhere()
    {
        using var h = new TrackerHarness();

        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            new[] { TestData.LocalPlayer(0), TestData.OtherPlayer(1) },
            3,
            1,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = 0 });
        Assert.Equal(TestData.LocalPrimaryId, h.Settings.Current.LocalPlayerPrimaryId);

        h.Send("UpdateState", TestData.Update(
            TestData.GuidB,
            new[] { TestData.OtherPlayer(0), TestData.LocalPlayer(1) },
            1,
            3,
            target: TestData.Target("Opponent", 0, 2)));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidB, WinnerTeamNum = 1 });

        IReadOnlyList<MatchRecord> matches = h.Repository.GetMatches();
        Assert.Equal(2, matches.Count);
        MatchRecord second = matches[0];
        Assert.Equal(TestData.GuidB, second.MatchGuid);
        Assert.Equal(MatchOutcome.Win, second.Outcome);
        Assert.Equal(1, second.LocalTeam);
        Assert.Equal("LocalPlayer", second.PlayerName);
    }

    [Fact]
    public void Local_Player_Not_First_Is_Identified_By_Target()
    {
        using var h = new TrackerHarness();
        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            new[] { TestData.OtherPlayer(1), TestData.LocalPlayer(0) },
            3,
            1,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = 0 });

        MatchRecord match = Assert.Single(h.Repository.GetMatches());
        Assert.Equal(MatchOutcome.Win, match.Outcome);
        Assert.Equal("LocalPlayer", match.PlayerName);
    }

    [Fact]
    public void Playlist_Is_Unknown_When_Id_Is_Missing()
    {
        using var h = new TrackerHarness();
        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            new[] { TestData.LocalPlayer(0), TestData.OtherPlayer(1) },
            3,
            1,
            playlistId: null,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = 0 });

        MatchRecord match = Assert.Single(h.Repository.GetMatches());
        Assert.Null(match.PlaylistId);
        Assert.Equal("Unknown", match.PlaylistName);
    }

    [Fact]
    public void Match_Without_Teams_Records_Result_With_Null_Scores()
    {
        using var h = new TrackerHarness();
        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            new[] { TestData.LocalPlayer(0), TestData.OtherPlayer(1) },
            0,
            0,
            target: TestData.Target("LocalPlayer", 0, 1),
            includeTeams: false));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = 0 });

        MatchRecord match = Assert.Single(h.Repository.GetMatches());
        Assert.Equal(MatchOutcome.Win, match.Outcome);
        Assert.Null(match.TeamScore);
        Assert.Null(match.OpponentScore);
    }

    [Fact]
    public void Offline_Match_With_Empty_Guid_Is_Recorded()
    {
        using var h = new TrackerHarness();
        h.Send("MatchCreated", new { MatchGuid = "" });
        h.Send("UpdateState", TestData.Update(
            "",
            new[] { TestData.LocalPlayer(0), TestData.OtherPlayer(1) },
            3,
            1,
            playlistId: 2,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("MatchEnded", new { MatchGuid = "", WinnerTeamNum = 0 });

        MatchRecord match = Assert.Single(h.Repository.GetMatches());
        Assert.Equal(MatchOutcome.Win, match.Outcome);
        Assert.Null(match.MatchGuid);
        Assert.StartsWith("offline:", match.MatchKey);
        Assert.Equal("Casual Doubles (2v2)", match.PlaylistName);
    }

    [Fact]
    public void Offline_Duplicate_MatchEnded_And_PostMatch_Updates_Are_Ignored()
    {
        using var h = new TrackerHarness();
        h.Send("MatchCreated", new { MatchGuid = "" });
        h.Send("UpdateState", TestData.Update(
            "",
            new[] { TestData.LocalPlayer(0), TestData.OtherPlayer(1) },
            3,
            1,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("MatchEnded", new { MatchGuid = "", WinnerTeamNum = 0 });
        Assert.Single(h.Repository.GetMatches());

        h.Send("UpdateState", TestData.Update(
            "",
            new[] { TestData.LocalPlayer(0), TestData.OtherPlayer(1) },
            3,
            1,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("MatchEnded", new { MatchGuid = "", WinnerTeamNum = 0 });

        Assert.Single(h.Repository.GetMatches());
        Assert.False(h.Tracker.Status.IsMatchActive);
    }

    [Fact]
    public void PostMatch_UpdateState_Does_Not_Reactivate_Online_Match()
    {
        using var h = new TrackerHarness();
        object[] players = { TestData.LocalPlayer(0), TestData.OtherPlayer(1) };
        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            players,
            3,
            1,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = 0 });

        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            players,
            3,
            1,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = 0 });

        Assert.Single(h.Repository.GetMatches());
        Assert.False(h.Tracker.Status.IsMatchActive);
    }

    [Fact]
    public void MatchEnded_For_Different_Guid_Is_Ignored()
    {
        using var h = new TrackerHarness();
        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            new[] { TestData.LocalPlayer(0), TestData.OtherPlayer(1) },
            3,
            1,
            target: TestData.Target("LocalPlayer", 0, 1)));

        h.Send("MatchEnded", new { MatchGuid = TestData.GuidB, WinnerTeamNum = 0 });
        Assert.Empty(h.Repository.GetMatches());
        Assert.True(h.Tracker.Status.IsMatchActive);

        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = 0 });
        Assert.Single(h.Repository.GetMatches());
    }

    [Fact]
    public void MatchDestroyed_Clears_Active_Status()
    {
        using var h = new TrackerHarness();
        h.Send("MatchCreated", new { MatchGuid = TestData.GuidA });
        Assert.True(h.Tracker.Status.IsMatchActive);

        h.Send("MatchDestroyed", new { MatchGuid = TestData.GuidA });
        Assert.False(h.Tracker.Status.IsMatchActive);
    }

    [Fact]
    public void Reset_Statistics_Then_New_Match_Counts_Only_New_Match()
    {
        using var h = new TrackerHarness();
        object[] players = { TestData.LocalPlayer(0), TestData.OtherPlayer(1) };

        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            players,
            3,
            1,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = 0 });

        Assert.Equal(1, h.Repository.ResetStatistics());

        h.Send("UpdateState", TestData.Update(
            TestData.GuidB,
            players,
            1,
            3,
            target: TestData.Target("LocalPlayer", 0, 1)));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidB, WinnerTeamNum = 1 });

        IReadOnlyList<MatchOutcome> counted = h.Repository.GetCountedOutcomes();
        Assert.Equal(new[] { MatchOutcome.Loss }, counted);
        DashboardStats stats = StatsCalculator.Compute(counted);
        Assert.Equal(0, stats.Wins);
        Assert.Equal(1, stats.Losses);
        Assert.Equal(0.0, stats.WinRate, 6);
        Assert.Equal(MatchOutcome.Loss, stats.CurrentStreakOutcome);
        Assert.Equal(1, stats.CurrentStreakLength);
        Assert.Equal(0, stats.HighestWinStreak);

        IReadOnlyList<MatchRecord> all = h.Repository.GetMatches();
        Assert.Equal(2, all.Count);
        Assert.Equal(1, all.Count(match => match.IsCounted));
    }

    [Fact]
    public void String_Encoded_MatchEnded_Data_Is_Handled()
    {
        using var h = new TrackerHarness();
        h.Send("UpdateState", TestData.Update(
            TestData.GuidA,
            new[] { TestData.LocalPlayer(0), TestData.OtherPlayer(1) },
            3,
            1,
            target: TestData.Target("LocalPlayer", 0, 1)));

        h.SendRaw("{\"Event\":\"MatchEnded\",\"Data\":\"{\\\"MatchGuid\\\":\\\"ABC123\\\",\\\"WinnerTeamNum\\\":\\\"0\\\"}\"}");

        MatchRecord match = Assert.Single(h.Repository.GetMatches());
        Assert.Equal(MatchOutcome.Win, match.Outcome);
    }
}
