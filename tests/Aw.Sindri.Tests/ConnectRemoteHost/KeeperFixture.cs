using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Features.ConnectRemoteHost;
using Aw.Sindri.Testing.Tunnel;
using Aw.Sindri.Tests.Server;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.ConnectRemoteHost;

/// <summary>One 'sindri remote connect' over fakes: ssh, the link through the tunnel, the hosts folder and a clock the test steps.</summary>
internal sealed class KeeperFixture
{
    internal const string Host = "host-a";

    internal FakeRemoteHostShell Shell { get; } = new();

    internal FakeTunnelLink Link { get; } = new();

    internal FakeLocalPorts Ports { get; } = new();

    internal InMemoryRemoteHostStore Store { get; } = new();

    internal RecordingTunnelWatcher Watcher { get; } = new();

    internal FakeTunnelProcesses Processes { get; } = new();

    internal SteppedClock Clock { get; } = new(new FakeTimeProvider(KnownInstants.Epoch));

    internal CancellationTokenSource Stop { get; } = new();

    internal ConnectRemoteHostService Service()
    {
        var dialer = new HostDialer(Shell, Link, Ports, Store, Clock);
        return new ConnectRemoteHostService(dialer, Shell, new KeeperPorts(Store, Link, Watcher, Processes, Clock));
    }

    /// <summary>Starts the keeper; it runs until <see cref="Stop"/> is cancelled or something needs the person.</summary>
    internal Task<Result<ConnectRemoteHostResponse>> Start(string host = Host, bool pair = true) =>
        Task.Run(async () => await Service().Handle(new ConnectRemoteHostRequest(host, "joi-laptop", pair), Stop.Token));

    /// <summary>Steps the clock a second at a time until <paramref name="done"/> holds.</summary>
    internal async Task Until(Func<bool> done)
    {
        for (var steps = 0; !done(); steps++)
        {
            Assert.True(steps < 600, "the keeper didn't get there in 600 steps");
            await Clock.Armed(done);
            if (!done())
            {
                await Clock.Step(TimeSpan.FromSeconds(1));
            }
        }
    }

    internal Task UntilPhase(TunnelPhase phase, int times = 1) => Until(() => Watcher.Phases.Count(p => p == phase) >= times);

    internal RemoteHostEntry Entry(string host = Host) => Store.Find(SshHost.Parse(host).Value).Value ?? throw new InvalidOperationException($"no entry for {host}");
}
