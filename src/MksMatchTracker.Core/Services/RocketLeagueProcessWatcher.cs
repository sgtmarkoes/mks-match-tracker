using System.Diagnostics;

namespace MksMatchTracker.Core.Services;

public sealed class RocketLeagueProcessWatcher : IDisposable
{
    private readonly TimeSpan _interval;
    private readonly object _gate = new();
    private CancellationTokenSource? _cts;
    private Task? _task;
    private bool _isRunning;

    public RocketLeagueProcessWatcher(TimeSpan? interval = null)
    {
        _interval = interval ?? TimeSpan.FromSeconds(2);
    }

    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _isRunning;
            }
        }
    }

    public event Action<bool>? RunningChanged;

    public void Start()
    {
        lock (_gate)
        {
            if (_task is not null)
            {
                return;
            }

            _cts = new CancellationTokenSource();
            Check();
            _task = Task.Run(() => RunAsync(_cts.Token));
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _cts?.Cancel();
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(_interval, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            Check();
        }
    }

    private void Check()
    {
        bool running = false;
        try
        {
            Process[] processes = Process.GetProcessesByName("RocketLeague");
            running = processes.Length > 0;
            foreach (Process process in processes)
            {
                process.Dispose();
            }
        }
        catch
        {
            running = false;
        }

        bool changed;
        lock (_gate)
        {
            changed = _isRunning != running;
            _isRunning = running;
        }

        if (changed)
        {
            try
            {
                RunningChanged?.Invoke(running);
            }
            catch
            {
                // UI listeners must not break the watcher.
            }
        }
    }
}
