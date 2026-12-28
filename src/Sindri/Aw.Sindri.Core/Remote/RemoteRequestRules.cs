using System.Globalization;

namespace Aw.Sindri.Core.Remote;

/// <summary>
/// The Host, Origin and fetch-metadata rules of the remote port (boards PR 13 as changed by issue 5561: an SSH tunnel, so the page is plain http on a loopback name
/// and the browser's port is whatever the person forwarded). Pure, so every case is a unit test.
/// <list type="bullet">
/// <item>Host must be a loopback name. A DNS name that resolves to 127.0.0.1 (DNS rebinding) still sends its own name, and is refused.</item>
/// <item>Origin, when sent, must be exactly 'http://' + the Host header. That makes "same origin" checkable without knowing the forwarded port, and it refuses
/// a page on another loopback port ('http://localhost:3000' calling ':8080'), which the browser counts as same-site.</item>
/// <item>Sec-Fetch-Site, when sent, must be 'same-origin', or 'none' (the person typed the address).</item>
/// </list>
/// </summary>
public static class RemoteRequestRules
{
    /// <summary>The header a remote client sends on every write. A cross-origin page can't add it without a preflight, which the remote port never answers.</summary>
    public const string MarkerHeader = "X-Sindri-Remote";

    /// <summary>The marker header's one value.</summary>
    public const string MarkerValue = "1";

    /// <summary>The WebSocket subprotocol a page offers and the server answers; the ticket rides beside it as a second offered protocol.</summary>
    public const string SocketProtocol = "sindri";

    /// <summary>The prefix of the offered protocol that carries a socket ticket: 'sindri.ticket.&lt;ticket&gt;'. A browser can put no header on a WebSocket, and a URL ends up in logs.</summary>
    public const string TicketProtocolPrefix = "sindri.ticket.";

    /// <summary>Whether a Host header names loopback: '127.0.0.1', 'localhost' or '[::1]', with or without a port.</summary>
    /// <param name="host">The Host header's value, or null.</param>
    /// <returns>True for a loopback name.</returns>
    public static bool HostAllowed(string? host)
    {
        if (string.IsNullOrEmpty(host))
        {
            return false;
        }

        var name = host;
        var colon = host.LastIndexOf(':');
        if (colon > host.LastIndexOf(']'))
        {
            if (!int.TryParse(host.AsSpan(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
            {
                return false;
            }

            name = host[..colon];
        }

        return string.Equals(name, "127.0.0.1", StringComparison.Ordinal)
            || string.Equals(name, "localhost", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "[::1]", StringComparison.Ordinal);
    }

    /// <summary>Whether an Origin header is the page this port served: absent, or exactly 'http://' + <paramref name="host"/>.</summary>
    /// <param name="origin">The Origin header's value, or null when it was not sent.</param>
    /// <param name="host">The Host header's value.</param>
    /// <returns>True when the request may go on.</returns>
    public static bool OriginAllowed(string? origin, string host)
    {
        ArgumentNullException.ThrowIfNull(host);
        return origin is null || string.Equals(origin, "http://" + host, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a Sec-Fetch-Site header fits a same-origin page or a typed address.</summary>
    /// <param name="fetchSite">The header's value, or null when it was not sent (an old browser, a native client).</param>
    /// <returns>True for null, 'same-origin' and 'none'.</returns>
    public static bool FetchSiteAllowed(string? fetchSite) =>
        fetchSite is null || string.Equals(fetchSite, "same-origin", StringComparison.Ordinal) || string.Equals(fetchSite, "none", StringComparison.Ordinal);
}
