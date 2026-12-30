using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>
/// Free loopback ports for workshop servers. Ports come from below the OS ephemeral range (Linux 32768, macOS 49152) and above Fetch's restricted ports (10080),
/// and availability is checked from the OS TCP table without opening a socket (falling back to bind-only probes if unreadable): any socket held in this process lives on
/// in a child between fork and exec and causes the port-free check or server bind to fail (#6572, #7386).
/// </summary>
internal sealed class WorkshopPortPool(int limit = WorkshopPortPool.Count)
{
    internal const int First = 11_000;
    internal const int Count = 9_000;

    private static readonly Lock _gate = new();
    private static readonly HashSet<int> _reserved = [];
    private static int _next = RandomNumberGenerator.GetInt32(Count);

    private readonly HashSet<int> _owned = [];

    /// <summary>Gets how many ports this pool instance currently holds.</summary>
    internal int OwnedCount
    {
        get
        {
            lock (_gate)
            {
                return _owned.Count;
            }
        }
    }

    /// <summary>Takes a free port and reserves it until <see cref="Return"/>.</summary>
    /// <returns>The port.</returns>
    internal int Take()
    {
        lock (_gate)
        {
            if (_owned.Count >= limit)
            {
                throw new InvalidOperationException("no free port for the workshop server");
            }

            var active = ActivePorts();
            for (var attempt = 0; attempt < Count; attempt++)
            {
                var port = First + _next;
                _next = (_next + 1) % Count;
                if (!_reserved.Contains(port) && IsFree(port, active))
                {
                    _ = _reserved.Add(port);
                    _ = _owned.Add(port);
                    return port;
                }
            }
        }

        throw new InvalidOperationException("no free port for the workshop server");
    }

    /// <summary>Gives ports back.</summary>
    /// <param name="ports">The ports.</param>
    internal void Return(IEnumerable<int> ports)
    {
        lock (_gate)
        {
            foreach (var port in ports)
            {
                if (_owned.Remove(port))
                {
                    _ = _reserved.Remove(port);
                }
            }
        }
    }

    /// <summary>Whether nothing listens on or holds <paramref name="port"/>.</summary>
    /// <param name="port">The port.</param>
    /// <param name="active">Active TCP ports from the OS table, or null to fall back to bind-only loopback probes.</param>
    /// <returns>True when free.</returns>
    internal static bool IsFree(int port, IReadOnlySet<int>? active) =>
        active is not null
            ? !active.Contains(port)
            : CanBind(IPAddress.Loopback, port) && (!Socket.OSSupportsIPv6 || CanBind(IPAddress.IPv6Loopback, port, allowUnavailable: true));

    /// <summary>Reads every TCP port currently listening or bound to a local connection without opening a socket, or null when unreadable.</summary>
    /// <returns>The active TCP ports, or null.</returns>
    internal static HashSet<int>? ActivePorts()
    {
        try
        {
            var tcp = IPGlobalProperties.GetIPGlobalProperties();
            HashSet<int> ports = [.. tcp.GetActiveTcpListeners().Select(static l => l.Port)];
            foreach (var connection in tcp.GetActiveTcpConnections())
            {
                _ = ports.Add(connection.LocalEndPoint.Port);
            }

            return ports;
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }

    private static bool CanBind(IPAddress address, int port, bool allowUnavailable = false)
    {
        try
        {
            using var probe = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            probe.Bind(new IPEndPoint(address, port));
            return true;
        }
        catch (SocketException e) when (allowUnavailable && e.SocketErrorCode is SocketError.AddressNotAvailable or SocketError.AddressFamilyNotSupported)
        {
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
