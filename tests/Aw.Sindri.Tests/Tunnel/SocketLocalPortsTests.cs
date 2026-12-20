using System.Net;
using System.Net.Sockets;
using Aw.Sindri.Infrastructure.Tunnel;

namespace Aw.Sindri.Tests.Tunnel;

/// <summary>Loopback ports as the OS sees them (tunnel design 5).</summary>
public sealed class SocketLocalPortsTests
{
    [Fact, Trait("Lane", "integration")]
    public void A_port_the_OS_hands_out_is_free_by_the_same_check()
    {
        var ports = new SocketLocalPorts();

        var port = ports.Free();

        Assert.InRange(port, 1, 65535);
        Assert.True(ports.IsFree(port));
    }

    [Fact, Trait("Lane", "integration")]
    public void A_port_a_listener_on_loopback_holds_is_not_free()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        Assert.False(new SocketLocalPorts().IsFree(port));
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(70000)]
    public void A_port_outside_1_to_65535_is_not_free(int port)
    {
        Assert.False(new SocketLocalPorts().IsFree(port));
    }
}
