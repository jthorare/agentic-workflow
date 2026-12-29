using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>
/// Free loopback ports for workshop servers. Ports come from below the OS ephemeral range (Linux 32768, macOS 49152) and above Fetch's restricted ports (10080),
/// and each probe binds without listening: a listening socket lives on in any child process between fork and exec and causes the port-free check or server bind to fail (#6572, #7386).
/// </summary>
internal sealed class WorkshopPortPool
{
    internal const int First = 11_000;
    internal const int Count = 9_000;

    private static readonly Lock _gate = new();
    private static readonly HashSet<int> _reserved = [];
    private static int _next = RandomNumberGenerator.GetInt32(Count);

    private readonly HashSet<int> _owned = [];

    /// <summary>Takes a free port and reserves it until <see cref="Return"/>.</summary>
    /// <returns>The port.</returns>
    internal int Take()
    {
        var active = ActiveListeners();
        lock (_gate)
        {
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

    /// <summary>Whether nothing listens on or holds <paramref name="port"/> on loopback.</summary>
    /// <param name="port">The port.</param>
    /// <param name="active">Currently active TCP listener ports, or null when the OS table couldn't be read.</param>
    /// <returns>True when free.</returns>
    internal static bool IsFree(int port, IReadOnlySet<int>? active) =>
        (active is null || !active.Contains(port))
        && CanBind(IPAddress.Loopback, port)
        && (!Socket.OSSupportsIPv6 || CanBind(IPAddress.IPv6Loopback, port, allowUnavailable: true));

    private static HashSet<int>? ActiveListeners()
    {
        try
        {
            return [.. IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(static l => l.Port)];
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
