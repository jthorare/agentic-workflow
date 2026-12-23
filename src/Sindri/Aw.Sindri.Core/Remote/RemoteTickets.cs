using System.Buffers.Text;
using System.Collections.Concurrent;

namespace Aw.Sindri.Core.Remote;

/// <summary>
/// Socket tickets (issue 5561): a page keeps its device credential in its own storage and sends it in a header, and a browser can put no header on a
/// WebSocket. So the page asks for a ticket with an authenticated request and offers it as a WebSocket subprotocol. A ticket is 256 random bits, opens one
/// socket, on the one path it was issued for, for the device that asked, within <see cref="RemoteSecrets.TicketLife"/>. Only its SHA-256 is kept, in memory:
/// a restart forgets every ticket, and the page asks again.
/// </summary>
/// <param name="entropy">Makes the ticket.</param>
/// <param name="clock">Decides the 30 seconds.</param>
public sealed class RemoteTickets(IRemoteEntropy entropy, TimeProvider clock)
{
    private const int MaxOpen = 256;

    private readonly ConcurrentDictionary<string, Issued> _open = new(StringComparer.Ordinal);

    /// <summary>Issues a ticket for one socket.</summary>
    /// <param name="device">The device that asked.</param>
    /// <param name="path">The path of the socket it will open ('/sindri/sessions/claude-code/abc/terminal').</param>
    /// <returns>The ticket and when it stops working.</returns>
    public (string Ticket, DateTimeOffset ExpiresAt) Issue(DeviceId device, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var now = clock.GetUtcNow();
        foreach (var (hash, issued) in _open)
        {
            if (issued.ExpiresAt <= now)
            {
                _ = _open.TryRemove(hash, out _);
            }
        }

        if (_open.Count >= MaxOpen)
        {
            _open.Clear();   // why: tickets live 30 seconds, so this many open ones is a client in a loop; it asks again
        }

        var ticket = Base64Url.EncodeToString(entropy.Bytes(32));
        var expires = now + RemoteSecrets.TicketLife;
        _open[RemoteSecrets.Hash(ticket)] = new Issued(device, path, expires);
        return (ticket, expires);
    }

    /// <summary>Uses a ticket up. One call can win: the entry is removed before it is judged, so a second socket with the same ticket finds nothing.</summary>
    /// <param name="ticket">The ticket the socket offered.</param>
    /// <param name="path">The path the socket is opening.</param>
    /// <returns>The device the ticket was issued to, or null when it is unknown, used, expired or for another path.</returns>
    public DeviceId? Redeem(string ticket, string path)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        ArgumentNullException.ThrowIfNull(path);
        return ticket.Length is > 0 and <= 128 && _open.TryRemove(RemoteSecrets.Hash(ticket), out var issued)
            && issued.ExpiresAt > clock.GetUtcNow() && string.Equals(issued.Path, path, StringComparison.Ordinal)
            ? issued.Device
            : null;
    }

    private sealed record Issued(DeviceId Device, string Path, DateTimeOffset ExpiresAt);
}
