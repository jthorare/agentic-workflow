using System.Collections.Concurrent;
using Microsoft.AspNetCore.Connections;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// The one piece of configuration Kestrel reads from this host (boards PR 13): the remote port's endpoint, 'Endpoints:Remote:Url', present while remote access
/// is on. Kestrel watches it (<see cref="LoopbackBinding"/> passes reloadOnChange), so setting it binds 127.0.0.1:&lt;remote port&gt; in the running process and
/// clearing it unbinds, without touching Sindri's own listener. It lives in memory: no file is read and no folder is watched.
/// </summary>
internal sealed class RemoteEndpointSource : ConfigurationProvider, IConfigurationSource
{
    /// <summary>The endpoint's name in Kestrel's configuration.</summary>
    internal const string Name = "Remote";

    private const string Key = "Endpoints:" + Name + ":Url";

    private readonly ConcurrentDictionary<int, bool> _opened = new();
    private readonly ConcurrentDictionary<string, ConnectionContext> _connections = new(StringComparer.Ordinal);

    /// <summary>Gets the address Kestrel is asked to listen on, or null while remote access is off.</summary>
    internal string? Url { get; private set; }

    /// <summary>
    /// Whether <paramref name="port"/> was ever the remote port in this process. The port can move to a free one and back, and Kestrel may still hold the old one for
    /// some seconds after it was closed: a request on it stays a remote one, and never counts as a call on Sindri's own port.
    /// </summary>
    /// <param name="port">The local port a request came in on.</param>
    /// <returns>True once Kestrel was asked to listen on it as the remote port.</returns>
    internal bool WasOpened(int port) => _opened.ContainsKey(port);

    public IConfigurationProvider Build(IConfigurationBuilder builder) => this;

    /// <summary>Runs one connection of the remote port and knows it while it lasts, whatever it is doing: a request that isn't complete yet, too.</summary>
    /// <param name="connection">The connection.</param>
    /// <param name="next">Kestrel's own handling.</param>
    /// <returns>When the connection ended.</returns>
    internal async Task Track(ConnectionContext connection, ConnectionDelegate next)
    {
        _ = _connections.TryAdd(connection.ConnectionId, connection);
        try
        {
            await next(connection).ConfigureAwait(false);
        }
        finally
        {
            _ = _connections.TryRemove(connection.ConnectionId, out _);
        }
    }

    /// <summary>Cuts every connection that is still open on the remote port.</summary>
    internal void Cut()
    {
        foreach (var connection in _connections.Values)
        {
            connection.Abort(new ConnectionAbortedException("remote access was turned off"));
        }
    }

    /// <summary>Asks Kestrel to listen on <paramref name="url"/>, or to stop when it is null.</summary>
    /// <param name="url">'http://127.0.0.1:&lt;port&gt;', or null.</param>
    internal void Set(string? url)
    {
        // why: a new dictionary, never a changed one: Kestrel reads the old one on its own thread while this runs
        var data = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (url is not null)
        {
            data[Key] = url;
            _ = _opened.TryAdd(new Uri(url).Port, value: true);   // before Kestrel hears of it, so its first request is a remote one already
        }

        Data = data;
        Url = url;
        OnReload();
    }
}
