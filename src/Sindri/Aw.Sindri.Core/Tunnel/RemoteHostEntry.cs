namespace Aw.Sindri.Core.Tunnel;

/// <summary>One host the person added (its 'host.json'). The device token is not here: it has its own owner-only file.</summary>
/// <param name="Host">The ssh host as the person named it.</param>
/// <param name="Phase">Where its tunnel stood at the last change. True only while <see cref="Keeper"/> still runs, except NeedsYou, which outlives the keeper.</param>
/// <param name="ChangedAt">When it last changed.</param>
public sealed record RemoteHostEntry(string Host, TunnelPhase Phase, DateTimeOffset ChangedAt)
{
    /// <summary>Gets what ssh resolves the host to ("user@name:22"), or null before the first connect.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the local port of the last connect, or null.</summary>
    public int? LocalPort { get; init; }

    /// <summary>Gets this machine's device name on the host, or null before pairing.</summary>
    public string? Device { get; init; }

    /// <summary>Gets when this machine paired, or null.</summary>
    public DateTimeOffset? PairedAt { get; init; }

    /// <summary>Gets the install id of the Sindri this computer paired with (the credential belongs to that install, not only to the alias), or null before the first connect.</summary>
    public string? Install { get; init; }

    /// <summary>Gets the host key ssh named when this computer paired ("type SHA256:..."), or null before the first connect.</summary>
    public string? HostKey { get; init; }

    /// <summary>Gets the error code behind a reconnect or a stop, or null.</summary>
    public string? Code { get; init; }

    /// <summary>Gets that error's text, or null.</summary>
    public string? Reason { get; init; }

    /// <summary>Gets the 'sindri remote connect' that keeps the tunnel, or null when none runs.</summary>
    public ProcessMark? Keeper { get; init; }

    /// <summary>The phase to show: a keeper that is gone leaves a host disconnected, unless it stopped on something the person must fix.</summary>
    /// <param name="keeperAlive">Whether <see cref="Keeper"/> still runs.</param>
    /// <returns>The phase.</returns>
    public TunnelPhase Shown(bool keeperAlive) => Phase == TunnelPhase.NeedsYou || keeperAlive ? Phase : TunnelPhase.Disconnected;
}
