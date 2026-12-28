using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Features.ConnectRemoteHost;
using Aw.Sindri.Host.RemoteLink;
using Aw.Sindri.Testing.Tunnel;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.ConnectRemoteHost;

/// <summary>One 'sindri remote connect' over the link library's fakes, the hosts folder in memory and a clock the test steps.</summary>
internal sealed class HostConnectFixture
{
    internal const string HostName = "host-a";

    internal HostConnectFixture()
    {
        Clock = new SteppedClock(new FakeTimeProvider(KnownInstants.Epoch));
        Rig = new LinkRig(Clock, "joi-laptop");
        Authorize(HostName);
    }

    internal SteppedClock Clock { get; }

    internal LinkRig Rig { get; }

    internal FakeComputer Machine => Rig.Machine;

    internal FakeSshTransport Ssh => Rig.Transport;

    internal FakeLinkHttp Http => Rig.Http;

    internal FakeSshResolver Resolver { get; } = new();

    internal InMemoryRemoteHostStore Store { get; } = new();

    internal RecordingTunnelWatcher Watcher { get; } = new();

    internal FakeTunnelProcesses Processes { get; } = new();

    internal CancellationTokenSource Stop { get; } = new();

    internal RemoteHostEntry Entry => Store.Find(Parsed(HostName)).Value ?? throw new InvalidOperationException("no entry");

    internal string? Token => Store.Token(Parsed(HostName)).Value?.Value;

    internal static SshHost Parsed(string host) => SshHost.Parse(host).Value;

    /// <summary>The host takes the key this link shows. The real ssh shows its own, which the link never sees.</summary>
    internal void Authorize(string host)
    {
        var id = LinkTunnel.IdOf(Parsed(host));
        Machine.AuthorizedKeys += $"{Rig.Keys.Of(id).Algorithm} {Rig.Keys.Of(id).Base64} sindri-phone:{id}\n";
    }

    internal ConnectRemoteHostService Service(IRemoteHostStore? store = null) =>
        new(new LinkTunnel(new LinkPieces(Ssh, Http, Rig.Keys, Rig.Ports.Answers), store ?? Store, Watcher, Clock), Resolver, store ?? Store, Watcher, Processes, Clock);

    /// <summary>Starts a connect; it runs until <see cref="Stop"/> is cancelled or something needs the person.</summary>
    internal Task<Result<ConnectRemoteHostResponse>> Start(string host = HostName, bool pair = true, IRemoteHostStore? store = null) =>
        Task.Run(async () => await Service(store).Handle(new ConnectRemoteHostRequest(host, "joi-laptop", pair), Stop.Token));

    /// <summary>Starts a connect and steps until it is connected.</summary>
    internal async Task<Task<Result<ConnectRemoteHostResponse>>> Connected(bool pair = true)
    {
        var times = Watcher.Phases.Count(static p => p == TunnelPhase.Connected) + 1;
        var run = Start(pair: pair);
        await Until(() => run.IsCompleted || (Reports(TunnelPhase.Connected) >= times && Store.Published(HostName) is not null));
        Assert.False(run.IsCompleted, run.IsCompleted ? string.Join('\n', Watcher.Told) : string.Empty);
        return run;
    }

    /// <summary>Ends the run the way Ctrl-C does.</summary>
    internal async Task<ConnectRemoteHostResponse> End(Task<Result<ConnectRemoteHostResponse>> run)
    {
        await Stop.CancelAsync();
        return (await Finished(run)).Value;
    }

    /// <summary>Waits for a run that was stopped. The clock stands still: a stop that needs it to move would keep a person waiting.</summary>
    internal static Task<Result<ConnectRemoteHostResponse>> Finished(Task<Result<ConnectRemoteHostResponse>> run) =>
        run.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, TestContext.Current.CancellationToken);

    /// <summary>Steps until the run ends by itself.</summary>
    internal async Task<Result<ConnectRemoteHostResponse>> Ended(Task<Result<ConnectRemoteHostResponse>> run)
    {
        await Until(() => run.IsCompleted);
        return await run;
    }

    internal int Reports(TunnelPhase phase) => Watcher.Phases.Count(p => p == phase);

    /// <summary>Waits until <paramref name="done"/> holds while the clock stands still.</summary>
    internal static async Task Seen(Func<bool> done)
    {
        for (var waited = 0; !done(); waited += 5)
        {
            Assert.True(waited < 10_000, "it didn't happen within 10 s");
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Steps the clock a second at a time until <paramref name="done"/> holds.</summary>
    internal async Task Until(Func<bool> done)
    {
        for (var steps = 0; !done(); steps++)
        {
            Assert.True(steps < 600, $"it didn't get there in 600 steps: {string.Join('\n', Watcher.Told)}");
            await Clock.Armed(done);
            if (!done())
            {
                await Clock.Step(TimeSpan.FromSeconds(1), done);
            }
        }
    }
}
