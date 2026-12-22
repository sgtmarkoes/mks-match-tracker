using MksMatchTracker.Core.Models;
using MksMatchTracker.Core.Services;
using Xunit;

namespace MksMatchTracker.Tests;

public sealed class StatsEventParserTests
{
    [Fact]
    public void Parses_Object_Data()
    {
        StatsEvent? statsEvent = StatsEventParser.Parse(
            "{\"Event\":\"MatchEnded\",\"Data\":{\"MatchGuid\":\"ABC\",\"WinnerTeamNum\":1}}");

        Assert.NotNull(statsEvent);
        Assert.Equal("MatchEnded", statsEvent!.EventName);
        MatchEndedData? data = statsEvent.Deserialize<MatchEndedData>();
        Assert.NotNull(data);
        Assert.Equal("ABC", data!.MatchGuid);
        Assert.Equal(1, data.WinnerTeamNum);
    }

    [Fact]
    public void Parses_String_Encoded_Data()
    {
        StatsEvent? statsEvent = StatsEventParser.Parse(
            "{\"Event\":\"MatchEnded\",\"Data\":\"{\\\"MatchGuid\\\":\\\"ABC\\\",\\\"WinnerTeamNum\\\":0}\"}");

        Assert.NotNull(statsEvent);
        MatchEndedData? data = statsEvent!.Deserialize<MatchEndedData>();
        Assert.NotNull(data);
        Assert.Equal("ABC", data!.MatchGuid);
        Assert.Equal(0, data.WinnerTeamNum);
    }

    [Fact]
    public void Parses_Envelope_Case_Insensitively()
    {
        StatsEvent? statsEvent = StatsEventParser.Parse(
            "{\"event\":\"MatchEnded\",\"data\":{\"matchGuid\":\"ABC\",\"winnerTeamNum\":1}}");

        Assert.NotNull(statsEvent);
        Assert.Equal("MatchEnded", statsEvent!.EventName);
        MatchEndedData? data = statsEvent.Deserialize<MatchEndedData>();
        Assert.NotNull(data);
        Assert.Equal("ABC", data!.MatchGuid);
        Assert.Equal(1, data.WinnerTeamNum);
    }

    [Fact]
    public void Deserializes_Numeric_Strings()
    {
        StatsEvent? statsEvent = StatsEventParser.Parse(
            "{\"Event\":\"UpdateState\",\"Data\":{\"MatchGuid\":\"ABC\",\"Players\":[{\"Name\":\"P\",\"TeamNum\":\"1\",\"Shortcut\":\"2\"}],\"Game\":{\"PlaylistId\":\"11\"}}}");

        Assert.NotNull(statsEvent);
        UpdateStateData? data = statsEvent!.Deserialize<UpdateStateData>();
        Assert.NotNull(data);
        Assert.Equal(11, data!.Game!.PlaylistId);
        Assert.Equal(1, data.Players![0].TeamNum);
        Assert.Equal(2, data.Players[0].Shortcut);
    }

    [Fact]
    public void Missing_Data_Becomes_Empty_Object()
    {
        StatsEvent? statsEvent = StatsEventParser.Parse("{\"Event\":\"MatchCreated\"}");

        Assert.NotNull(statsEvent);
        MatchEventData? data = statsEvent!.Deserialize<MatchEventData>();
        Assert.NotNull(data);
        Assert.Null(data!.MatchGuid);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"Data\":{}}")]
    [InlineData("{\"Event\":\"\"}")]
    [InlineData("{\"Event\":123}")]
    public void Returns_Null_For_Malformed_Or_Incomplete_Envelopes(string json)
    {
        Assert.Null(StatsEventParser.Parse(json));
    }
}
