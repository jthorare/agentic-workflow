using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Tests.ConnectRemoteHost;

/// <summary>A connect to a Sindri whose remote port is still opening says so once and goes on trying (issue 6055).</summary>
public sealed class HostStartingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_connect_says_once_that_sindri_is_still_starting_and_connects_without_a_second_command()
    {
        var f = new HostConnectFixture();
        (f.Machine.Listening, f.Machine.PortOpening) = (false, true);
        var run = f.Start();

        await f.Until(() => f.Ssh.Commands.Count >= 4);
        (f.Machine.Listening, f.Machine.PortOpening) = (true, false);
        await f.Until(() => f.Reports(TunnelPhase.Connected) == 1);

        _ = Assert.Single(f.Watcher.Told, static t => t.SindriStarting);
        _ = await f.End(run);
    }
}
