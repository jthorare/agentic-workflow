using System.Net;
using System.Net.Sockets;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Free ports of this computer for the servers of the runs. A port stays held until its server starts, and no two open runs get the same one.</summary>
internal sealed class WorkshopPortPool
{
    private readonly Lock _gate = new();
    private readonly Dictionary<int, TcpListener?> _taken = [];

    /// <summary>Takes a free port and holds it.</summary>
    /// <returns>The port.</returns>
    internal int Take()
    {
        lock (_gate)
        {
            while (true)
            {
                var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;

                // why: a server that listens on ::1 alone leaves 127.0.0.1 free, so the system can offer the port of an open run again
                if (_taken.TryAdd(port, listener))
                {
                    return port;
                }

                listener.Dispose();
            }
        }
    }

    /// <summary>Lets go of a port right before its server starts; it still belongs to the run.</summary>
    /// <param name="port">The port.</param>
    internal void Open(int port)
    {
        lock (_gate)
        {
            _taken.GetValueOrDefault(port)?.Dispose();
            _taken[port] = null;
        }
    }

    /// <summary>Gives ports back.</summary>
    /// <param name="ports">The ports.</param>
    internal void Return(IEnumerable<int> ports)
    {
        lock (_gate)
        {
            foreach (var port in ports)
            {
                _ = _taken.Remove(port, out var listener);
                listener?.Dispose();
            }
        }
    }
}
