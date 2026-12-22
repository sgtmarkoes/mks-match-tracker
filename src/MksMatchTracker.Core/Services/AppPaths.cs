namespace MksMatchTracker.Core.Services;

public sealed class AppPaths
{
    public string DataDirectory { get; }
    public string DatabasePath { get; }
    public string SettingsPath { get; }
    public string LogPath { get; }

    public AppPaths(string? dataDirectory = null)
    {
        DataDirectory = dataDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MKSMatchTracker");
        DatabasePath = Path.Combine(DataDirectory, "matches.db");
        SettingsPath = Path.Combine(DataDirectory, "settings.json");
        LogPath = Path.Combine(DataDirectory, "app.log");
    }

    public static AppPaths Default => new();
}
