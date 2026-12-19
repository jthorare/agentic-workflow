namespace Aw.Sindri.Core.Remote;

/// <summary>
/// Whether remote access is on (the 'remote_state' row). It is on until a person turns it off: whenever Sindri runs, the remote port is open on 127.0.0.1.
/// A person's 'sindri remote off' is stored, so it holds over a restart and an upgrade.
/// </summary>
/// <param name="Enabled">False only after 'sindri remote off'.</param>
/// <param name="ChangedAt">When it last changed; null when nobody ever changed it (on).</param>
/// <param name="ChangedBy">The actor that changed it, or null.</param>
public sealed record RemoteState(bool Enabled, DateTimeOffset? ChangedAt, string? ChangedBy)
{
    /// <summary>Gets the state of a box where nobody ever turned remote access off: on.</summary>
    public static RemoteState Default { get; } = new(Enabled: true, ChangedAt: null, ChangedBy: null);
}
