using System.Net;
using System.Net.Sockets;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Infrastructure.Tunnel;

/// <summary>Loopback ports, asked of the OS by binding. ssh binds the port a moment later, so a port can still be taken in between: ssh then exits (ExitOnForwardFailure) and says so.</summary>
internal sealed class SocketLocalPorts : ILocalPorts
{
    /// <inheritdoc />
    public bool IsFree(int port)
    {
        if (port is <= 0 or > IPEndPoint.MaxPort)
        {
            return false;
        }

        try
        {
            using var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public int Free()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
