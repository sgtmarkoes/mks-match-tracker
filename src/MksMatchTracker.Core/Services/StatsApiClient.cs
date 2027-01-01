using System.Net.Sockets;
using MksMatchTracker.Core.Models;

namespace MksMatchTracker.Core.Services;

public enum StatsApiConnectionState
{
    Disconnected,
    Connecting,
    Connected
}

public sealed class StatsApiClient : IDisposable
{
    private readonly string _host;
    private readonly int _port;
    private readonly TimeSpan _reconnectDelay;
    private readonly object _gate = new();

    private CancellationTokenSource? _cts;
    private Task? _task;
    private StatsApiConnectionState _state = StatsApiConnectionState.Disconnected;

    public StatsApiClient(string host, int port, TimeSpan? reconnectDelay = null)
    {
        _host = host;
        _port = port;
        _reconnectDelay = reconnectDelay ?? TimeSpan.FromSeconds(2);
    }

    public int Port => _port;

    public StatsApiConnectionState State
    {
        get
        {
            lock (_gate)
            {
                return _state;
            }
        }
    }

    public event Action<StatsApiConnectionState>? StateChanged;
    public event Action<StatsEvent>? EventReceived;
    public event Action<string>? Diagnostic;

    public void Start()
    {
        lock (_gate)
        {
            if (_cts is { IsCancellationRequested: false }) return;
            var previous = _task;
            var priorSource = _cts;
            var source = _cts = new CancellationTokenSource();
            _task = Task.Run(async () =>
            {
                if (previous != null) await previous.ConfigureAwait(false);
                priorSource?.Dispose();
                await RunAsync(source.Token).ConfigureAwait(false);
            });
        }
    }

    public void Stop()
    {
        lock (_gate) _cts?.Cancel();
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
            SetState(StatsApiConnectionState.Connecting);

            try
            {
                using var client = new TcpClient { NoDelay = true };
                await client.ConnectAsync(_host, _port, cancellationToken).ConfigureAwait(false);
                SetState(StatsApiConnectionState.Connected);

                using NetworkStream stream = client.GetStream();
                var framer = new JsonObjectFramer();
                byte[] buffer = new byte[16 * 1024];

                while (!cancellationToken.IsCancellationRequested)
                {
                    int read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)
                        .ConfigureAwait(false);
                    if (read == 0)
                    {
                        break;
                    }

                    IReadOnlyList<string> messages = framer.Append(buffer.AsSpan(0, read));
                    foreach (string message in messages)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        StatsEvent? statsEvent = StatsEventParser.Parse(message);
                        if (statsEvent is null)
                        {
                            ReportDiagnostic("Ignored a malformed Stats API message.");
                            continue;
                        }

                        try
                        {
                            EventReceived?.Invoke(statsEvent);
                        }
                        catch (Exception ex)
                        {
                            ReportDiagnostic($"Stats event handler failed: {ex.Message}");
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                ReportDiagnostic($"Stats API connection: {ex.Message}");
            }

            SetState(StatsApiConnectionState.Disconnected);

            try
            {
                await Task.Delay(_reconnectDelay, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        SetState(StatsApiConnectionState.Disconnected);
    }

    private void SetState(StatsApiConnectionState next)
    {
        bool changed;
        lock (_gate)
        {
            changed = _state != next;
            _state = next;
        }

        if (changed)
        {
            try
            {
                StateChanged?.Invoke(next);
            }
            catch
            {
                // UI listeners must not break the receive loop.
            }
        }
    }

    private void ReportDiagnostic(string message)
    {
        try
        {
            Diagnostic?.Invoke(message);
        }
        catch
        {
            // Diagnostics must never break the receive loop.
        }
    }
}
