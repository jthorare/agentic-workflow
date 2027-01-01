using System.Net;
using System.Net.Sockets;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Workflows.DevServer;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>#6786: the computer may hand out the same free port twice; the give-up test must still count three attempts.</summary>
[Lane(TestLane.Integration)]
public sealed class TemporalDevServerPortRepeatTests : IDisposable
{
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    [Fact(Timeout = 90_000)]
    public async Task A_free_port_handed_out_twice_does_not_add_picks()
    {
        var ct = TestContext.Current.CancellationToken;
        using var rival = new TcpListener(IPAddress.Loopback, 0);
        rival.Start();
        var asked = 0;
        var last = 0;
        var picks = new PortPicks(((IPEndPoint)rival.LocalEndpoint).Port, () => ++asked == 2 ? last : last = FreePort());   // the second free port is the first one again
        var server = new TemporalDevServer(ChildEnvironment.Start, picks.Pick);

        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => server.StartAsync(new TemporalServerStart(PinnedTemporal.Path(), _home.Path), ct));

        Assert.Equal(TemporalDevServer.MaxPortAttempts * 3, picks.Picked);
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
