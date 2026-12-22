using MksMatchTracker.Core.Services;

namespace MksMatchTracker;

public sealed class AppServices : IDisposable
{
    private bool _started;
    private bool _disposed;

    public AppPaths Paths { get; }
    public SettingsService Settings { get; }
    public MatchRepository Repository { get; }
    public MatchTracker Tracker { get; }
    public StatsApiClient StatsClient { get; }
    public RocketLeagueProcessWatcher ProcessWatcher { get; }
    public StartupService Startup { get; }
    public StatsApiConfig StatsConfig { get; private set; }
    public bool AutoStart { get; }

    public AppServices(AppPaths paths, bool autoStart = true)
    {
        Paths = paths;
        AutoStart = autoStart;
        AppLog.Configure(paths.LogPath);

        Settings = new SettingsService(paths.SettingsPath);
        Repository = new MatchRepository(paths.DatabasePath);
        Repository.Initialize();

        StatsConfig = StatsApiConfig.LoadDefault();
        int port = StatsConfig.Port > 0 ? StatsConfig.Port : StatsApiConfig.DefaultPort;
        StatsClient = new StatsApiClient("127.0.0.1", port);
        Tracker = new MatchTracker(Repository, Settings);
        ProcessWatcher = new RocketLeagueProcessWatcher();
        Startup = new StartupService();

        StatsClient.EventReceived += Tracker.HandleEvent;
        StatsClient.Diagnostic += message => AppLog.Write("StatsApi: " + message);
        Tracker.MatchSkipped += reason => AppLog.Write("Tracker: " + reason);
        Tracker.MatchRecorded += record => AppLog.Write(
            $"Recorded {record.Outcome} | {record.PlaylistName} | {record.TeamScore}-{record.OpponentScore} | {record.MatchKey}");
    }

    public void ReloadStatsConfig()
    {
        StatsConfig = StatsApiConfig.LoadDefault();
    }

    public void Start()
    {
        if (!AutoStart || _started || _disposed)
        {
            return;
        }

        _started = true;
        AppLog.Write(
            $"Starting. Stats API port {StatsConfig.Port}, config found={StatsConfig.Found}, enabled={StatsConfig.Enabled}.");
        StatsClient.Start();
        ProcessWatcher.Start();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StatsClient.Dispose();
        ProcessWatcher.Dispose();
    }
}
