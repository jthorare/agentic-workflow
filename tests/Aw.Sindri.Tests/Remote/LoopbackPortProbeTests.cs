using System.Net;
using System.Net.Sockets;
using Aw.Kernel.Testing;
using Aw.Sindri.Host.Remote;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// The looks before a bind (#6572). A look that listened lived on for an instant in every process the host started, and Kestrel's bind of the remote port was refused
/// meanwhile. So a look binds and never listens, and the last test holds the reason that is enough.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class LoopbackPortProbeTests
{
    [Fact]
    public void A_port_with_a_listener_is_held()
    {
        using var other = new TcpListener(IPAddress.Loopback, 0);
        other.Start();

        Assert.True(LoopbackPortProbe.Held(((IPEndPoint)other.LocalEndpoint).Port));
    }

    [Fact]
    public void A_port_nobody_holds_is_not_held_and_stays_free_after_the_look()
    {
        var port = TestPort.Free();

        Assert.False(LoopbackPortProbe.Held(port));
        using var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
    }

    // What a look leaves behind in a child process until its exec: a socket that is bound and doesn't listen. Only Linux is known to let a listener in beside it.
    [Fact]
    public void On_Linux_a_socket_that_is_only_bound_refuses_no_listener()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "only Linux is known to let a listener in beside a bound socket");
        var port = TestPort.Free();
        using var look = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        look.Bind(new IPEndPoint(IPAddress.Loopback, port));

        using var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, port));
        listener.Listen();

        Assert.True(LoopbackPortProbe.Held(port));   // and a look still sees the listener
    }
}
