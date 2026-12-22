using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using MksMatchTracker.Core.Models;
using MksMatchTracker.Core.Services;
using Xunit;

namespace MksMatchTracker.Tests;

public sealed class StatsApiClientIntegrationTests
{
    [Fact]
    public async Task Connects_Receives_Fragmented_And_Concatenated_Messages_And_Reconnects()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var client = new StatsApiClient("127.0.0.1", port, TimeSpan.FromMilliseconds(50));
        var events = new ConcurrentQueue<StatsEvent>();
        var firstConnected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reconnected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int connectionCount = 0;

        client.EventReceived += statsEvent => events.Enqueue(statsEvent);
        client.StateChanged += state =>
        {
            if (state != StatsApiConnectionState.Connected)
            {
                return;
            }

            if (Interlocked.Increment(ref connectionCount) == 1)
            {
                firstConnected.TrySetResult(true);
            }
            else
            {
                reconnected.TrySetResult(true);
            }
        };

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        client.Start();

        try
        {
            using (TcpClient first = await listener.AcceptTcpClientAsync(timeout.Token))
            {
                await firstConnected.Task.WaitAsync(timeout.Token);

                string updateState =
                    "{\"Event\":\"UpdateState\",\"Data\":{\"MatchGuid\":\"G1\",\"Players\":[{\"Name\":\"A {B}\",\"TeamNum\":0,\"Shortcut\":1}],\"Game\":{\"PlaylistId\":11}}}";
                string matchEnded =
                    "{\"Event\":\"MatchEnded\",\"Data\":\"{\\\"MatchGuid\\\":\\\"G1\\\",\\\"WinnerTeamNum\\\":0}\"}";
                byte[] bytes = Encoding.UTF8.GetBytes(updateState + "\r\n" + matchEnded);

                NetworkStream stream = first.GetStream();
                await stream.WriteAsync(bytes.AsMemory(0, 17), timeout.Token);
                await Task.Delay(30, timeout.Token);
                await stream.WriteAsync(bytes.AsMemory(17), timeout.Token);
                await stream.FlushAsync(timeout.Token);

                await WaitUntilAsync(() => events.Count >= 2, timeout.Token);

                StatsEvent[] received = events.ToArray();
                Assert.Equal("UpdateState", received[0].EventName);
                Assert.Equal("MatchEnded", received[1].EventName);

                UpdateStateData? update = received[0].Deserialize<UpdateStateData>();
                Assert.NotNull(update);
                Assert.Equal("G1", update!.MatchGuid);
                Assert.Equal("A {B}", update.Players![0].Name);
                Assert.Equal(11, update.Game!.PlaylistId);

                MatchEndedData? ended = received[1].Deserialize<MatchEndedData>();
                Assert.NotNull(ended);
                Assert.Equal("G1", ended!.MatchGuid);
                Assert.Equal(0, ended.WinnerTeamNum);
            }

            using TcpClient second = await listener.AcceptTcpClientAsync(timeout.Token);
            await reconnected.Task.WaitAsync(timeout.Token);
            Assert.True(second.Connected);
        }
        finally
        {
            client.Dispose();
            listener.Stop();
        }
    }

    [Fact]
    public async Task Malformed_Message_Does_Not_Stop_Subsequent_Events()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var client = new StatsApiClient("127.0.0.1", port, TimeSpan.FromMilliseconds(50));
        var events = new ConcurrentQueue<StatsEvent>();
        var diagnostics = new ConcurrentQueue<string>();
        var connected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        client.EventReceived += statsEvent => events.Enqueue(statsEvent);
        client.Diagnostic += message => diagnostics.Enqueue(message);
        client.StateChanged += state =>
        {
            if (state == StatsApiConnectionState.Connected)
            {
                connected.TrySetResult(true);
            }
        };

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        client.Start();

        try
        {
            using TcpClient accepted = await listener.AcceptTcpClientAsync(timeout.Token);
            await connected.Task.WaitAsync(timeout.Token);

            string payload =
                "{\"Event\":\"\"}" +
                "{\"Event\":\"MatchCreated\",\"Data\":{\"MatchGuid\":\"G2\"}}";
            byte[] bytes = Encoding.UTF8.GetBytes(payload);
            NetworkStream stream = accepted.GetStream();
            await stream.WriteAsync(bytes, timeout.Token);
            await stream.FlushAsync(timeout.Token);

            await WaitUntilAsync(() => events.Count >= 1, timeout.Token);

            StatsEvent received = Assert.Single(events);
            Assert.Equal("MatchCreated", received.EventName);
            Assert.Contains(diagnostics, message => message.Contains("malformed", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            client.Dispose();
            listener.Stop();
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
    {
        while (!condition())
        {
            await Task.Delay(20, cancellationToken);
        }
    }
}
