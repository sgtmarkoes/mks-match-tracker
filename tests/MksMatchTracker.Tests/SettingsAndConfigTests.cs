using MksMatchTracker.Core.Models;
using MksMatchTracker.Core.Services;
using Xunit;

namespace MksMatchTracker.Tests;

public sealed class SettingsServiceTests
{
    [Fact]
    public void Loads_Defaults_When_File_Is_Missing()
    {
        using var temp = new TempDirectory();
        var service = new SettingsService(Path.Combine(temp.Path, "settings.json"));

        AppSettings settings = service.Current;

        Assert.Equal(TextSizeOption.Normal, settings.TextSize);
        Assert.Equal(WindowSizeOption.Default, settings.WindowSize);
        Assert.False(settings.StartWithWindows);
        Assert.False(settings.MinimizeToTray);
        Assert.Equal(string.Empty, settings.LocalPlayerPrimaryId);
    }

    [Fact]
    public void Update_Persists_And_Reloads()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "settings.json");
        var service = new SettingsService(path);

        Assert.True(service.Update(settings =>
        {
            settings.TextSize = TextSizeOption.Large;
            settings.WindowSize = WindowSizeOption.Compact;
            settings.StartWithWindows = true;
            settings.MinimizeToTray = true;
            settings.LocalPlayerPrimaryId = "Steam|1|0";
        }));

        var reloaded = new SettingsService(path);
        AppSettings current = reloaded.Current;
        Assert.Equal(TextSizeOption.Large, current.TextSize);
        Assert.Equal(WindowSizeOption.Compact, current.WindowSize);
        Assert.True(current.StartWithWindows);
        Assert.True(current.MinimizeToTray);
        Assert.Equal("Steam|1|0", current.LocalPlayerPrimaryId);
    }

    [Fact]
    public void Corrupt_File_Falls_Back_To_Defaults()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, "{ this is not valid json");

        var service = new SettingsService(path);

        Assert.Equal(TextSizeOption.Normal, service.Current.TextSize);
        Assert.Equal(WindowSizeOption.Default, service.Current.WindowSize);
    }

    [Fact]
    public void Overlay_Defaults_Are_Sane()
    {
        using var temp = new TempDirectory();
        var service = new SettingsService(Path.Combine(temp.Path, "settings.json"));

        AppSettings settings = service.Current;

        Assert.False(settings.OverlayEnabled);
        Assert.Null(settings.OverlayLeft);
        Assert.Null(settings.OverlayTop);
        Assert.Equal(AppSettings.DefaultOverlayWidth, settings.OverlayWidth);
        Assert.Equal(AppSettings.DefaultOverlayHeight, settings.OverlayHeight);
        Assert.Equal(AppSettings.DefaultOverlayOpacity, settings.OverlayOpacity);
    }

    [Fact]
    public void Overlay_Settings_Persist_And_Reload()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "settings.json");
        var service = new SettingsService(path);

        Assert.True(service.Update(settings =>
        {
            settings.OverlayEnabled = true;
            settings.OverlayLeft = 120.5;
            settings.OverlayTop = 48.25;
            settings.OverlayWidth = 360;
            settings.OverlayHeight = 96;
            settings.OverlayOpacity = 0.65;
        }));

        var reloaded = new SettingsService(path);
        AppSettings current = reloaded.Current;
        Assert.True(current.OverlayEnabled);
        Assert.Equal(120.5, current.OverlayLeft);
        Assert.Equal(48.25, current.OverlayTop);
        Assert.Equal(360, current.OverlayWidth);
        Assert.Equal(96, current.OverlayHeight);
        Assert.Equal(0.65, current.OverlayOpacity);
    }

    [Fact]
    public void Overlay_Settings_Are_Clamped_On_Load()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, """
            {
              "OverlayEnabled": true,
              "OverlayWidth": 5000,
              "OverlayHeight": 1,
              "OverlayOpacity": 9.5
            }
            """);

        AppSettings current = new SettingsService(path).Current;

        Assert.True(current.OverlayEnabled);
        Assert.Equal(AppSettings.MaxOverlayWidth, current.OverlayWidth);
        Assert.Equal(AppSettings.MinOverlayHeight, current.OverlayHeight);
        Assert.Equal(AppSettings.MaxOverlayOpacity, current.OverlayOpacity);
    }

    [Fact]
    public void Clone_Copies_Overlay_Settings()
    {
        var settings = new AppSettings
        {
            OverlayEnabled = true,
            OverlayLeft = 10,
            OverlayTop = 20,
            OverlayWidth = 320,
            OverlayHeight = 80,
            OverlayOpacity = 0.5
        };

        AppSettings clone = settings.Clone();

        Assert.True(clone.OverlayEnabled);
        Assert.Equal(10, clone.OverlayLeft);
        Assert.Equal(20, clone.OverlayTop);
        Assert.Equal(320, clone.OverlayWidth);
        Assert.Equal(80, clone.OverlayHeight);
        Assert.Equal(0.5, clone.OverlayOpacity);
    }
}

public sealed class StatsApiConfigTests
{
    [Fact]
    public void LoadFromFile_Reads_Enabled_Config()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "TAStatsAPI.ini");
        File.WriteAllText(path, """
            [TAGame.MatchStatsExporter_TA]
            Port=49123
            WebPort=49124
            PacketSendRate=1

            [IniVersion]
            0=1786210121.000000
            """);

        StatsApiConfig config = StatsApiConfig.LoadFromFile(path);

        Assert.True(config.Found);
        Assert.True(config.Enabled);
        Assert.Equal(49123, config.Port);
        Assert.Equal(1f, config.PacketSendRate);
        Assert.Null(config.Error);
    }

    [Fact]
    public void LoadFromFile_Detects_Disabled_Config()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "TAStatsAPI.ini");
        File.WriteAllText(path, """
            [TAGame.MatchStatsExporter_TA]
            Port=49123
            PacketSendRate=0
            """);

        StatsApiConfig config = StatsApiConfig.LoadFromFile(path);

        Assert.True(config.Found);
        Assert.False(config.Enabled);
        Assert.Equal(49123, config.Port);
    }

    [Fact]
    public void LoadFromFile_Handles_Missing_File()
    {
        using var temp = new TempDirectory();
        StatsApiConfig config = StatsApiConfig.LoadFromFile(Path.Combine(temp.Path, "missing.ini"));

        Assert.False(config.Found);
        Assert.False(config.Enabled);
        Assert.Equal(StatsApiConfig.DefaultPort, config.Port);
    }

    [Fact]
    public void LoadFromFile_Handles_Missing_Section()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "TAStatsAPI.ini");
        File.WriteAllText(path, "[SomethingElse]\nPort=49123\nPacketSendRate=1\n");

        StatsApiConfig config = StatsApiConfig.LoadFromFile(path);

        Assert.True(config.Found);
        Assert.False(config.Enabled);
        Assert.NotNull(config.Error);
    }
}

public sealed class StatsApiConfiguratorTests
{
    [Fact]
    public void Enable_Sets_PacketSendRate_And_Preserves_Other_Content()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "TAStatsAPI.ini");
        File.WriteAllText(path, "[TAGame.MatchStatsExporter_TA]\nPort=49123\nWebPort=49124\nPacketSendRate=0\n\n[IniVersion]\n0=1786210121.000000\n");

        StatsApiConfig config = StatsApiConfigurator.Enable(path);

        Assert.True(config.Enabled);
        Assert.Equal(49123, config.Port);
        Assert.Equal(1f, config.PacketSendRate);
        string text = File.ReadAllText(path);
        Assert.Contains("WebPort=49124", text);
        Assert.Contains("[IniVersion]", text);
        Assert.Contains("0=1786210121.000000", text);
    }

    [Fact]
    public void Enable_Creates_File_When_Missing()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "Config", "TAStatsAPI.ini");

        StatsApiConfig config = StatsApiConfigurator.Enable(path);

        Assert.True(File.Exists(path));
        Assert.True(config.Enabled);
        Assert.Equal(StatsApiConfig.DefaultPort, config.Port);
    }

    [Fact]
    public void Enable_Appends_Section_When_Missing()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "TAStatsAPI.ini");
        File.WriteAllText(path, "[SomethingElse]\nPort=1234\n");

        StatsApiConfig config = StatsApiConfigurator.Enable(path);

        Assert.True(config.Enabled);
        Assert.Equal(StatsApiConfig.DefaultPort, config.Port);
        Assert.Contains("[SomethingElse]", File.ReadAllText(path));
    }

    [Fact]
    public void Enable_Adds_Rate_And_Port_When_Keys_Are_Missing()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "TAStatsAPI.ini");
        File.WriteAllText(path, "[TAGame.MatchStatsExporter_TA]\nWebPort=49124\n");

        StatsApiConfig config = StatsApiConfigurator.Enable(path);

        Assert.True(config.Enabled);
        Assert.Equal(StatsApiConfig.DefaultPort, config.Port);
        Assert.Contains("WebPort=49124", File.ReadAllText(path));
    }

    [Fact]
    public void Enable_Keeps_Custom_Port()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "TAStatsAPI.ini");
        File.WriteAllText(path, "[TAGame.MatchStatsExporter_TA]\r\nPort=50000\r\nPacketSendRate=0\r\n");

        StatsApiConfig config = StatsApiConfigurator.Enable(path);

        Assert.True(config.Enabled);
        Assert.Equal(50000, config.Port);
        Assert.Contains("\r\n", File.ReadAllText(path));
    }
}

public sealed class PlaylistCatalogTests
{
    [Theory]
    [InlineData(10, "Ranked Duel (1v1)")]
    [InlineData(11, "Ranked Doubles (2v2)")]
    [InlineData(13, "Ranked Standard (3v3)")]
    [InlineData(28, "Ranked Rumble")]
    [InlineData(99, "Playlist 99")]
    public void Maps_Known_And_Unknown_Playlist_Ids(int id, string expected)
    {
        Assert.Equal(expected, PlaylistCatalog.GetName(id));
    }

    [Fact]
    public void Missing_Playlist_Is_Unknown()
    {
        Assert.Equal("Unknown", PlaylistCatalog.GetName(null));
        Assert.Equal("Unknown", PlaylistCatalog.GetName(0));
    }
}
