using System.Net;
using System.Net.Sockets;
using Aw.Redaction;
using Aw.Workshop.Core.Proxy;

namespace Aw.Workshop.Infrastructure.Proxy;

internal sealed class ProxyServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly SocketTracker _sockets = new();
    private readonly TrafficRingBuffer _traffic;
    private readonly ProxyConnection _connection;
    private readonly Task _acceptLoop;
    private int _disposed;

    internal ProxyServer(WorkshopProxyOptions options, string token, TimeProvider clock, IRedactor redactor)
    {
        _traffic = new TrafficRingBuffer(options.TrafficCapacity, redactor);
        _listener = new TcpListener(options.BindIPv6Loopback ? IPAddress.IPv6Loopback : IPAddress.Loopback, options.ProxyPort);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        var forwarder = new ProxyForwarder(new ProxyForwarderContext(
            options.UpstreamHost,
            options.UpstreamPort,
            options.RequestGate,
            clock,
            _traffic,
            _sockets));
        _connection = new ProxyConnection((IPEndPoint)_listener.LocalEndpoint, token, forwarder);
        _acceptLoop = Task.Run(AcceptLoopAsync, _cts.Token);
    }

    internal int Port { get; }

    internal IReadOnlyList<WorkshopTrafficEntry> TrafficSnapshot() => _traffic.Snapshot();

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, value: 1) != 0)
        {
            return;
        }

        await _cts.CancelAsync().ConfigureAwait(false);
        _listener.Stop();
        _listener.Dispose();
        try
        {
            await _acceptLoop.ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            _ = ex;
        }

        await _sockets.CloseAllAndDrainAsync().ConfigureAwait(false);
        _cts.Dispose();
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_cts.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                break;
            }

            var socketId = _sockets.TrackSocket(client);
            if (socketId == 0)
            {
                continue;
            }

            _sockets.RunTracked(() => HandleClientAsync(client, socketId));
        }
    }

    private async Task HandleClientAsync(TcpClient client, long socketId)
    {
        using (client)
        {
            try
            {
                await _connection.ServeAsync(client, _cts.Token).ConfigureAwait(false);
            }
            finally
            {
                _sockets.ReleaseSocket(socketId);
            }
        }
    }
}
