using MksMatchTracker.Core.Services;

namespace MksMatchTracker;

public sealed class AppServices : IDisposable
{
    private System.Threading.Timer? _retry;
    private int _retryRunning;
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
        int port = StatsConfig.Port is > 0 and <= 65535 ? StatsConfig.Port : StatsApiConfig.DefaultPort;
        StatsClient = new StatsApiClient("127.0.0.1", port);
        Tracker = new MatchTracker(Repository, Settings);
        ProcessWatcher = new RocketLeagueProcessWatcher();
        Startup = new StartupService();

        StatsClient.EventReceived += e =>
        {
            if (ProcessWatcher.IsRunning) Tracker.HandleEvent(e);
        };
        ProcessWatcher.RunningChanged += GameChanged;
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
        _retry = new System.Threading.Timer(_ =>
        {
            if (Interlocked.Exchange(ref _retryRunning, 1) != 0) return;
            try
            {
                if (StatsClient.State != StatsApiConnectionState.Connected)
                    Tracker.ExpireDisconnected(DateTime.UtcNow);
                if (Tracker.PendingCount > 0) Tracker.RetryPending();
            }
            finally { Interlocked.Exchange(ref _retryRunning, 0); }
        }, null, 5000, 5000);
        ProcessWatcher.Start();
    }

    private void GameChanged(bool running)
    {
        if (running && !_disposed)
        {
            ReloadStatsConfig();
            if (StatsConfig.Enabled && StatsConfig.Port == StatsClient.Port) StatsClient.Start();
        }
        else
        {
            StatsClient.Stop();
            Tracker.GameExited();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ProcessWatcher.RunningChanged -= GameChanged;
        _retry?.Dispose();
        StatsClient.Dispose();
        ProcessWatcher.Dispose();
    }
}
