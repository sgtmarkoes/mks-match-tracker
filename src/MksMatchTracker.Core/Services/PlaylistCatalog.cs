namespace MksMatchTracker.Core.Services;

public static class PlaylistCatalog
{
    private static readonly IReadOnlyDictionary<int, string> Names = new Dictionary<int, string>
    {
        [1] = "Casual Duel (1v1)",
        [2] = "Casual Doubles (2v2)",
        [3] = "Casual Standard (3v3)",
        [4] = "Casual Chaos (4v4)",
        [6] = "Private Match",
        [10] = "Ranked Duel (1v1)",
        [11] = "Ranked Doubles (2v2)",
        [12] = "Ranked Solo Standard (3v3)",
        [13] = "Ranked Standard (3v3)",
        [15] = "Snow Day",
        [16] = "Rocket Labs",
        [17] = "Hoops",
        [18] = "Rumble",
        [19] = "Workshop",
        [20] = "Custom Training Editor",
        [21] = "Custom Training",
        [22] = "Tournament",
        [23] = "Dropshot",
        [24] = "LAN Match",
        [25] = "Anniversary",
        [26] = "FaceIt",
        [27] = "Ranked Hoops",
        [28] = "Ranked Rumble",
        [29] = "Ranked Dropshot",
        [30] = "Ranked Snow Day",
        [34] = "Auto Tournament"
    };

    public static string GetName(int? playlistId)
    {
        if (playlistId is not int id || id <= 0)
        {
            return "Unknown";
        }

        return Names.TryGetValue(id, out string? name) ? name : $"Playlist {id}";
    }
}
