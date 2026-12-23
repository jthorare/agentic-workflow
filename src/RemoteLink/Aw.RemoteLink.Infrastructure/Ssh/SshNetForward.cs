using Aw.RemoteLink.Core;
using Renci.SshNet;

namespace Aw.RemoteLink.Infrastructure.Ssh;

/// <summary>One SSH.NET port forward, from a free loopback port here to a port the computer can reach.</summary>
internal sealed class SshNetForward : ISshForward
{
    internal const string Loopback = "127.0.0.1";
    private readonly SshClient _client;
#pragma warning disable CA2213 // why: DisposeAsync disposes it on its own thread, where a hang harms nobody
    private readonly ForwardedPortLocal _port;
#pragma warning restore CA2213
    private readonly Func<bool> _dropped;
    private readonly TimeProvider _clock;
    private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _closed;

    internal SshNetForward(SshClient client, string remoteHost, int remotePort, Func<bool> dropped, TimeProvider clock)
    {
        (_client, _dropped, _clock) = (client, dropped, clock);
        _port = new ForwardedPortLocal(Loopback, 0, remoteHost, (uint)remotePort);
        _port.RequestReceived += (_, _) => _asked.TrySetResult();
    }

    public int LocalPort { get; private set; }

    /// <summary>Gets a task that completes when the first connection came in and the computer is asked for it.</summary>
    internal Task Asked => _asked.Task;

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0)
        {
            return;
        }

        if (_dropped())
        {
            _ = Aside.Start(_port.Dispose);
            return;
        }

        await Aside.Within(_port.Dispose, SshNetLimits.Close, _clock).ConfigureAwait(false);
    }

    internal void Start()
    {
        _client.AddForwardedPort(_port);
        _port.Start();
        LocalPort = (int)_port.BoundPort;
    }
}
