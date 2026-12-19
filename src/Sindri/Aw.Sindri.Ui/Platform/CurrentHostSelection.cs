namespace Aw.Sindri.Ui.Platform;

/// <summary>
/// Which host the app talks to: null is this computer. The desktop head builds one, hands it to its endpoint and token sources
/// and to <see cref="SindriPlatform.HostSelection"/>; the shell sets it from the preference at start and when the person
/// switches. The control plane follower's own re-read then moves the whole app to the other server.
/// </summary>
public sealed class CurrentHostSelection
{
    private string? _host;

    /// <summary>Raised after <see cref="Host"/> changed (any thread).</summary>
    public event EventHandler? Changed;

    /// <summary>Gets the host the app talks to, or null for this computer.</summary>
    public string? Host => Volatile.Read(ref _host);

    /// <summary>Picks the host.</summary>
    /// <param name="host">The ssh host, or null (or blank) for this computer.</param>
    public void Set(string? host)
    {
        var next = string.IsNullOrWhiteSpace(host) ? null : host.Trim();
        if (!string.Equals(Interlocked.Exchange(ref _host, next), next, StringComparison.Ordinal))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
