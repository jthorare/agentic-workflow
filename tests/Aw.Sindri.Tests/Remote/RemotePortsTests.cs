using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Tests.Remote;

/// <summary>Which port the remote listener takes, and the ports it refuses.</summary>
[Lane(TestLane.Unit)]
public sealed class RemotePortsTests
{
    [Theory]
    [InlineData(null, 7411)]
    [InlineData("", 7411)]
    [InlineData("7494", 7494)]
    [InlineData("0", 7411)]
    [InlineData("65536", 7411)]
    [InlineData("-1", 7411)]
    [InlineData("74 94", 7411)]
    [InlineData("port", 7411)]
    public void The_port_is_AW_SINDRI_REMOTE_PORT_when_it_is_a_port_and_7411_otherwise(string? value, int expected) =>
        Assert.Equal(expected, RemotePorts.From(name => name == "AW_SINDRI_REMOTE_PORT" ? value : null));

    [Theory]
    [InlineData(7410, 7410)]   // Sindri's own port: every local caller class lives there
    [InlineData(80, 7410)]     // the sandbox proxy dials 80 and 443, so a sandbox could reach it
    [InlineData(443, 7410)]
    public void A_port_a_sandbox_can_reach_is_refused_with_the_fix(int port, int sindriPort)
    {
        var refusal = RemotePorts.Refusal(port, sindriPort);

        Assert.NotNull(refusal);
        Assert.Contains("fix: set AW_SINDRI_REMOTE_PORT", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void Any_other_port_is_taken() => Assert.Null(RemotePorts.Refusal(7411, 7410));
}
