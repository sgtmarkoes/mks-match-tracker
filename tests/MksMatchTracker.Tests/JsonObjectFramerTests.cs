using System.Text;
using MksMatchTracker.Core.Services;
using Xunit;

namespace MksMatchTracker.Tests;

public sealed class JsonObjectFramerTests
{
    [Fact]
    public void Extracts_Concatenated_Objects()
    {
        var framer = new JsonObjectFramer();
        string first = "{\"Event\":\"MatchCreated\",\"Data\":{\"MatchGuid\":\"A\"}}";
        string second = "{\"Event\":\"MatchEnded\",\"Data\":{\"MatchGuid\":\"A\",\"WinnerTeamNum\":0}}";

        IReadOnlyList<string> messages = framer.Append(Encoding.UTF8.GetBytes(first + second));

        Assert.Equal(2, messages.Count);
        Assert.Equal(first, messages[0]);
        Assert.Equal(second, messages[1]);
    }

    [Fact]
    public void Reassembles_Object_Split_Across_Reads()
    {
        var framer = new JsonObjectFramer();
        string json = "{\"Event\":\"UpdateState\",\"Data\":{\"MatchGuid\":\"A\",\"Game\":{\"PlaylistId\":11}}}";
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        var messages = new List<string>();

        foreach (byte b in bytes)
        {
            messages.AddRange(framer.Append(new[] { b }));
        }

        Assert.Single(messages);
        Assert.Equal(json, messages[0]);
    }

    [Fact]
    public void Ignores_Braces_Inside_Strings_And_Handles_Escapes()
    {
        var framer = new JsonObjectFramer();
        string json = "{\"Event\":\"UpdateState\",\"Data\":{\"Name\":\"A {B} \\\"C\\\" \\\\\"}}";

        IReadOnlyList<string> messages = framer.Append(Encoding.UTF8.GetBytes(json));

        Assert.Single(messages);
        Assert.Equal(json, messages[0]);
        Assert.NotNull(StatsEventParser.Parse(messages[0]));
    }

    [Fact]
    public void Skips_Leading_Noise_And_Whitespace()
    {
        var framer = new JsonObjectFramer();
        string json = "{\"Event\":\"MatchCreated\",\"Data\":{}}";

        IReadOnlyList<string> messages = framer.Append(Encoding.UTF8.GetBytes("\r\n  noise " + json + "\r\n"));

        Assert.Single(messages);
        Assert.Equal(json, messages[0]);
    }

    [Fact]
    public void Handles_Multiple_Objects_With_A_Partial_Tail()
    {
        var framer = new JsonObjectFramer();
        string first = "{\"Event\":\"A\",\"Data\":{}}";
        string second = "{\"Event\":\"B\",\"Data\":{\"X\":1}}";
        byte[] secondBytes = Encoding.UTF8.GetBytes(second);

        IReadOnlyList<string> firstBatch = framer.Append(Encoding.UTF8.GetBytes(first + second[..10]));
        Assert.Single(firstBatch);
        Assert.Equal(first, firstBatch[0]);

        IReadOnlyList<string> secondBatch = framer.Append(secondBytes.AsSpan(10));
        Assert.Single(secondBatch);
        Assert.Equal(second, secondBatch[0]);
    }
}
