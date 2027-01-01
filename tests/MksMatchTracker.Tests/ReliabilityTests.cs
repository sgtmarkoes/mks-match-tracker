using Microsoft.Data.Sqlite;
using MksMatchTracker.Core.Models;
using MksMatchTracker.Core.Services;
using Xunit;

namespace MksMatchTracker.Tests;

public class ReliabilityTests
{
    private static void Start(TrackerHarness h, int team = 0) =>
        h.Send("UpdateState", TestData.Update(TestData.GuidA,
            new[] { TestData.LocalPlayer(team), TestData.OtherPlayer(1-team) }, 2, 1,
            target: TestData.Target("LocalPlayer", team, 1)));

    private static void Finish(TrackerHarness h) =>
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = 0 });

    [Fact]
    public void InvalidEndDoesNotConsumeOnlineMatch()
    {
        using var h = new TrackerHarness();
        Start(h);
        h.Send("MatchEnded", new { WinnerTeamNum = 1 });
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidA, WinnerTeamNum = "invalid" });
        Assert.True(h.Tracker.Status.IsMatchActive);
        Finish(h);
        Assert.Equal(MatchOutcome.Win, Assert.Single(h.Recorded).Outcome);
    }

    [Fact]
    public void FailedInsertRetriesExactlyOnceAfterRecovery()
    {
        using var h = new TrackerHarness();
        using var db = new SqliteConnection("Data Source=" + h.Repository.DatabasePath);
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TRIGGER fail BEFORE INSERT ON Matches BEGIN SELECT RAISE(ABORT,'test failure'); END;";
        command.ExecuteNonQuery();
        Start(h);
        Finish(h);
        Assert.Empty(h.Recorded);
        Assert.Equal(1, h.Tracker.PendingCount);
        command.CommandText = "DROP TRIGGER fail;";
        command.ExecuteNonQuery();
        h.Tracker.RetryPending();
        h.Tracker.RetryPending();
        Assert.Equal(0, h.Tracker.PendingCount);
        Assert.Single(h.Recorded);
        Assert.Single(h.Repository.GetMatches());
    }

    [Fact]
    public void MissingRememberedPlayerCannotBeReplacedBySpectatorTarget()
    {
        using var h = new TrackerHarness();
        Start(h);
        Finish(h);
        h.Send("UpdateState", TestData.Update(TestData.GuidB, new[] { TestData.OtherPlayer() },
            1, 0, target: TestData.Target("Opponent", 1, 2)));
        h.Send("MatchEnded", new { MatchGuid = TestData.GuidB, WinnerTeamNum = 0 });
        Assert.Single(h.Recorded);
        Assert.Equal(TestData.LocalPrimaryId, h.Settings.Current.LocalPlayerPrimaryId);
    }

    [Fact]
    public void SamePlayerCanChangeTeam()
    {
        using var h = new TrackerHarness();
        Start(h);
        Start(h, 1);
        Finish(h);
        Assert.Equal(MatchOutcome.Loss, Assert.Single(h.Recorded).Outcome);
    }

    [Fact]
    public void ExitAndExtendedInterruptionClearActiveMatch()
    {
        using var h = new TrackerHarness();
        Start(h);
        h.Tracker.ExpireDisconnected(DateTime.UtcNow.AddSeconds(5));
        Assert.True(h.Tracker.Status.IsMatchActive);
        h.Tracker.ExpireDisconnected(DateTime.UtcNow.AddMinutes(2));
        Assert.False(h.Tracker.Status.IsMatchActive);
        Start(h);
        h.Tracker.GameExited();
        Assert.False(h.Tracker.Status.IsMatchActive);
        Assert.Empty(h.Recorded);
    }

    [Fact]
    public void PlaybackSurvivesRoundStart()
    {
        using var h = new TrackerHarness();
        var id = new { MatchGuid = TestData.GuidA };
        h.Send("ReplayCreated", id);
        h.Send("MatchInitialized", id);
        h.Send("RoundStarted", id);
        Start(h);
        Finish(h);
        Assert.True(h.Tracker.Status.IsReplaySession);
        Assert.Empty(h.Recorded);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65536)]
    [InlineData(49124)]
    public void InvalidPortLeavesConfigIntact(int port)
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "test.ini");
        var original = $"[TAGame.MatchStatsExporter_TA]\nPort={port}\nPacketSendRate=1";
        File.WriteAllText(path, original);
        Assert.False(StatsApiConfig.LoadFromFile(path).Enabled);
        Assert.Throws<InvalidDataException>(() => StatsApiConfigurator.Enable(path));
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Fact]
    public void OverlayPreferencesSurviveRestart()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        Assert.True(new SettingsService(path).Update(x =>
        {
            x.OverlayLocked = true;
            x.OverlayLayout = OverlayLayout.Minimal;
            x.Metrics = OverlayMetrics.WinRate | OverlayMetrics.Streak;
            x.Theme = AppTheme.Ocean;
            x.Animations = false;
            x.OverlayLeft = -210;
            x.OverlayHeight = 42;
        }));
        var saved = new SettingsService(path).Current;
        Assert.True(saved.OverlayLocked);
        Assert.Equal(OverlayLayout.Minimal, saved.OverlayLayout);
        Assert.Equal(OverlayMetrics.WinRate | OverlayMetrics.Streak, saved.Metrics);
        Assert.Equal(AppTheme.Ocean, saved.Theme);
        Assert.False(saved.Animations);
        Assert.Equal(-210, saved.OverlayLeft);
        Assert.Equal(42, saved.OverlayHeight);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"Metrics\":0,\"Theme\":99,\"OverlayLayout\":-1}")]
    public void MissingOrInvalidPreferencesKeepOverlayVisible(string json)
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, json);
        var saved = new SettingsService(path).Current;
        Assert.Equal(OverlayMetrics.All, saved.Metrics);
        Assert.Equal(AppTheme.Midnight, saved.Theme);
        Assert.Equal(OverlayLayout.Auto, saved.OverlayLayout);
        Assert.True(saved.Animations);
    }
}
