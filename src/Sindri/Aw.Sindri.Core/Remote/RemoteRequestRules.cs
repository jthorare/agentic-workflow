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

    /// <summary>The device token's cookie. HttpOnly, SameSite=Strict, host-only, and not Secure: Safari drops a Secure cookie on http://localhost (WebKit bugs 232088, 218980).</summary>
    public const string CookieName = "sindri_device";

    /// <summary>
    /// The device cookie's name for one install: 'sindri_device_' and the first 8 characters of the install id. A browser keeps one cookie jar per host name
    /// whatever the port, so tunnels to two hosts (127.0.0.1:7411 and 127.0.0.1:7412) would overwrite one shared name.
    /// </summary>
    /// <param name="installKey">The install id (<see cref="IPairedDeviceStore.InstallKey"/>).</param>
    /// <returns>The name.</returns>
    public static string CookieNameFor(string installKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installKey);
        return CookieName + "_" + (installKey.Length > 8 ? installKey[..8] : installKey);
    }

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

    /// <summary>
    /// Whether a request authenticated by the cookie must carry an Origin: every write, and every WebSocket upgrade (a browser sends the cookie on a cross-site
    /// WebSocket, and only the Origin tells the pages apart). A bearer token is never sent by a browser on its own, so it needs none.
    /// </summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="upgrade">True for a WebSocket upgrade.</param>
    /// <returns>True when a missing Origin refuses the request.</returns>
    public static bool CookieNeedsOrigin(string method, bool upgrade)
    {
        ArgumentNullException.ThrowIfNull(method);
        return upgrade || IsWrite(method);
    }

    /// <summary>Whether a method changes state: anything but GET, HEAD and OPTIONS.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <returns>True for a write.</returns>
    public static bool IsWrite(string method)
    {
        ArgumentNullException.ThrowIfNull(method);
        return !(string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase) || string.Equals(method, "HEAD", StringComparison.OrdinalIgnoreCase)
            || string.Equals(method, "OPTIONS", StringComparison.OrdinalIgnoreCase));
    }
}
