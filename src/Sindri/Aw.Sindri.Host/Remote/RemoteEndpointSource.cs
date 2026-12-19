namespace Aw.Sindri.Host.Remote;

/// <summary>
/// The one piece of configuration Kestrel reads from this host (boards PR 13): the remote port's endpoint, 'Endpoints:Remote:Url', present while remote access
/// is on. Kestrel watches it (<see cref="LoopbackBinding"/> passes reloadOnChange), so setting it binds 127.0.0.1:&lt;remote port&gt; in the running process and
/// clearing it unbinds, without touching Sindri's own listener. It lives in memory: no file is read and no folder is watched.
/// </summary>
internal sealed class RemoteEndpointSource : ConfigurationProvider, IConfigurationSource
{
    private const string Key = "Endpoints:Remote:Url";

    /// <summary>Gets the address Kestrel is asked to listen on, or null while remote access is off.</summary>
    internal string? Url { get; private set; }

    /// <summary>Gets a value indicating whether the remote port was ever asked to open in this process. Until then no request is a remote one, whatever port it came in on.</summary>
    internal bool EverOpened { get; private set; }

    public IConfigurationProvider Build(IConfigurationBuilder builder) => this;

    /// <summary>Asks Kestrel to listen on <paramref name="url"/>, or to stop when it is null.</summary>
    /// <param name="url">'http://127.0.0.1:&lt;port&gt;', or null.</param>
    internal void Set(string? url)
    {
        // why: a new dictionary, never a changed one: Kestrel reads the old one on its own thread while this runs
        var data = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (url is not null)
        {
            data[Key] = url;
        }

        Data = data;
        Url = url;
        EverOpened |= url is not null;
        OnReload();
    }
}
