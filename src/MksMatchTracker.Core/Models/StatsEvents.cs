using System.Text.Json;
using System.Text.Json.Serialization;

namespace MksMatchTracker.Core.Models;

public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };
}

public sealed record StatsEvent(string EventName, JsonElement Data)
{
    public T? Deserialize<T>() where T : class
    {
        try
        {
            return Data.Deserialize<T>(JsonDefaults.Options);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }
}

public sealed class UpdateStateData
{
    public string? MatchGuid { get; set; }
    public List<PlayerData>? Players { get; set; }
    public GameData? Game { get; set; }
}

public sealed class PlayerData
{
    public string? Name { get; set; }
    public string? PrimaryId { get; set; }
    public int? Shortcut { get; set; }
    public int? TeamNum { get; set; }
    public int? Score { get; set; }
    public int? Goals { get; set; }
    public int? Assists { get; set; }
    public int? Saves { get; set; }
    public int? Shots { get; set; }
    public bool? bLocalPlayer { get; set; }
    public bool? IsLocalPlayer { get; set; }
}

public sealed class GameData
{
    public List<TeamData>? Teams { get; set; }
    public int? PlaylistId { get; set; }
    public int? TimeSeconds { get; set; }
    public bool? bOvertime { get; set; }
    public bool? bReplay { get; set; }
    public bool? bHasWinner { get; set; }
    public string? Winner { get; set; }
    public string? Arena { get; set; }
    public bool? bHasTarget { get; set; }
    public TargetData? Target { get; set; }
}

public sealed class TeamData
{
    public string? Name { get; set; }
    public int? TeamNum { get; set; }
    public int? Score { get; set; }
}

public sealed class TargetData
{
    public string? Name { get; set; }
    public int? Shortcut { get; set; }
    public int? TeamNum { get; set; }
}

public sealed class MatchEventData
{
    public string? MatchGuid { get; set; }
}

public sealed class MatchEndedData
{
    public string? MatchGuid { get; set; }
    public int? WinnerTeamNum { get; set; }
}

public sealed class ReplayCreatedData
{
    public string? MatchGuid { get; set; }
    public string? FileName { get; set; }
    public string? Date { get; set; }
}
