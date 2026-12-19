namespace Aw.Sindri.Core.Remote;

/// <summary>Whether remote access is on (the 'remote_state' row). It survives a restart, so an always-on host comes back reachable.</summary>
/// <param name="Enabled">True after 'sindri remote on'.</param>
/// <param name="ChangedAt">When it last changed; null when it never did (off).</param>
/// <param name="ChangedBy">The actor that changed it, or null.</param>
public sealed record RemoteState(bool Enabled, DateTimeOffset? ChangedAt, string? ChangedBy)
{
    /// <summary>Gets the state of a box that never turned remote access on.</summary>
    public static RemoteState Off { get; } = new(Enabled: false, ChangedAt: null, ChangedBy: null);
}
