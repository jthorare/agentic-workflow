using System.Net;
using System.Net.Sockets;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// The port picker of a start whose frontend port (each attempt's first pick) is one another listener holds. The computer may hand out
/// the same free port twice and the server then picks again (#6786), so the others are made distinct here: every attempt takes three picks.
/// </summary>
internal sealed class PortPicks(int rival, Func<int> freePort)
{
    private readonly HashSet<int> _given = [rival];

    /// <summary>How many times the server asked for a port.</summary>
    public int Picked { get; private set; }

    public int Pick() => ++Picked % 3 == 1 ? rival : Distinct(_given, freePort);

    /// <summary>A port from <paramref name="freePort"/> that <paramref name="given"/> doesn't hold yet; it is added.</summary>
    public static int Distinct(HashSet<int> given, Func<int> freePort)
    {
        var port = freePort();
        while (!given.Add(port))
        {
            port = freePort();
        }

        return port;
    }

    /// <summary>A loopback port that was free a moment ago.</summary>
    public static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
