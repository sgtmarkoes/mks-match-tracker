using MksMatchTracker.Core.Models;
using MksMatchTracker.Core.Services;
using Xunit;

namespace MksMatchTracker.Tests;

public sealed class MatchRepositoryTests
{
    [Fact]
    public void Persists_And_Reloads_Match_Records()
    {
        using var temp = new TempDirectory();
        string dbPath = Path.Combine(temp.Path, "matches.db");
        var repository = new MatchRepository(dbPath);
        repository.Initialize();

        DateTime playedAt = new(2026, 12, 22, 14, 30, 0, DateTimeKind.Utc);
        MatchRecord record = TestData.Record("guid:ABC", MatchOutcome.Win, playedAt, teamScore: 4, opponentScore: 2);
        Assert.True(repository.TryInsert(record));

        var reloaded = new MatchRepository(dbPath);
        reloaded.Initialize();
        IReadOnlyList<MatchRecord> matches = reloaded.GetMatches();

        MatchRecord saved = Assert.Single(matches);
        Assert.Equal("guid:ABC", saved.MatchKey);
        Assert.Equal("ABC", saved.MatchGuid);
        Assert.Equal(playedAt, saved.PlayedAtUtc);
        Assert.Equal(MatchOutcome.Win, saved.Outcome);
        Assert.Equal(11, saved.PlaylistId);
        Assert.Equal("Ranked Doubles (2v2)", saved.PlaylistName);
        Assert.Equal("LocalPlayer", saved.PlayerName);
        Assert.Equal(0, saved.LocalTeam);
        Assert.Equal(1, saved.OpponentTeam);
        Assert.Equal(0, saved.WinnerTeamNum);
        Assert.Equal(4, saved.TeamScore);
        Assert.Equal(2, saved.OpponentScore);
        Assert.True(saved.IsCounted);
    }

    [Fact]
    public void Duplicate_Match_Key_Is_Ignored()
    {
        using var temp = new TempDirectory();
        var repository = new MatchRepository(Path.Combine(temp.Path, "matches.db"));
        repository.Initialize();

        MatchRecord record = TestData.Record("guid:ABC", MatchOutcome.Win, DateTime.UtcNow);
        Assert.True(repository.TryInsert(record));
        Assert.False(repository.TryInsert(record));
        Assert.Single(repository.GetMatches());
    }

    [Fact]
    public void Null_Scores_Round_Trip()
    {
        using var temp = new TempDirectory();
        var repository = new MatchRepository(Path.Combine(temp.Path, "matches.db"));
        repository.Initialize();

        repository.TryInsert(TestData.Record("guid:ABC", MatchOutcome.Win, DateTime.UtcNow, teamScore: null, opponentScore: null));

        MatchRecord saved = Assert.Single(repository.GetMatches());
        Assert.Null(saved.TeamScore);
        Assert.Null(saved.OpponentScore);
    }

    [Fact]
    public void GetMatches_Returns_Newest_First()
    {
        using var temp = new TempDirectory();
        var repository = new MatchRepository(Path.Combine(temp.Path, "matches.db"));
        repository.Initialize();

        DateTime now = DateTime.UtcNow;
        repository.TryInsert(TestData.Record("guid:OLD", MatchOutcome.Win, now.AddHours(-2)));
        repository.TryInsert(TestData.Record("guid:NEW", MatchOutcome.Loss, now));

        IReadOnlyList<MatchRecord> matches = repository.GetMatches();
        Assert.Equal(2, matches.Count);
        Assert.Equal("guid:NEW", matches[0].MatchKey);
        Assert.Equal("guid:OLD", matches[1].MatchKey);
    }

    [Fact]
    public void ClearHistory_Deletes_All_Matches_And_Counted_Outcomes()
    {
        using var temp = new TempDirectory();
        var repository = new MatchRepository(Path.Combine(temp.Path, "matches.db"));
        repository.Initialize();

        DateTime now = DateTime.UtcNow;
        repository.TryInsert(TestData.Record("guid:A", MatchOutcome.Win, now.AddMinutes(-2)));
        repository.TryInsert(TestData.Record("guid:B", MatchOutcome.Loss, now.AddMinutes(-1)));

        int deleted = repository.ClearHistory();

        Assert.Equal(2, deleted);
        Assert.Empty(repository.GetMatches());
        Assert.Empty(repository.GetCountedOutcomes());
    }

    [Fact]
    public void ResetStatistics_Excludes_Existing_Matches_And_New_Matches_Count()
    {
        using var temp = new TempDirectory();
        var repository = new MatchRepository(Path.Combine(temp.Path, "matches.db"));
        repository.Initialize();

        DateTime now = DateTime.UtcNow;
        repository.TryInsert(TestData.Record("guid:A", MatchOutcome.Win, now.AddMinutes(-3)));
        repository.TryInsert(TestData.Record("guid:B", MatchOutcome.Win, now.AddMinutes(-2)));

        int updated = repository.ResetStatistics();

        Assert.Equal(2, updated);
        Assert.Empty(repository.GetCountedOutcomes());
        IReadOnlyList<MatchRecord> afterReset = repository.GetMatches();
        Assert.Equal(2, afterReset.Count);
        Assert.All(afterReset, match => Assert.False(match.IsCounted));

        repository.TryInsert(TestData.Record("guid:C", MatchOutcome.Loss, now.AddMinutes(-1)));

        Assert.Equal(new[] { MatchOutcome.Loss }, repository.GetCountedOutcomes());
        Assert.Equal(3, repository.GetMatches().Count);
        Assert.Equal(1, repository.GetMatches().Count(match => match.IsCounted));
    }
}
