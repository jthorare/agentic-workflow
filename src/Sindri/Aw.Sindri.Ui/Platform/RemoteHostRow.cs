namespace Aw.Sindri.Ui.Platform;

/// <summary>
/// One remote host as the app shows it. It never holds a pair code or a token: the keeper keeps those, and the app only
/// reads the host's files when it talks to it.
/// </summary>
public sealed class RemoteHostRow
{
    /// <summary>A row.</summary>
    /// <param name="host">The ssh host as the person named it.</param>
    /// <param name="phase">Where its tunnel stands.</param>
    /// <param name="target">What ssh resolves the host to, or null before the first connect.</param>
    /// <param name="localPort">The loopback port while connected, else null.</param>
    /// <param name="paired">True when this computer holds a device token for the host.</param>
    /// <param name="code">The error code behind a reconnect or a stop, else null.</param>
    /// <param name="reason">That error's text (ssh's own words and the fix), else null.</param>
    public RemoteHostRow(string host, RemoteHostPhase phase, string? target = null, int? localPort = null, bool paired = false, string? code = null, string? reason = null)
    {
        (Host, Phase, Target, LocalPort, Paired, Code, Reason) = (host, phase, target, localPort, paired, code, reason);
    }

    /// <summary>Gets the ssh host as the person named it.</summary>
    public string Host { get; }

    /// <summary>Gets where the host's tunnel stands.</summary>
    public RemoteHostPhase Phase { get; }

    /// <summary>Gets what ssh resolves the host to, or null when not known yet.</summary>
    public string? Target { get; }

    /// <summary>Gets the loopback port while connected, else null.</summary>
    public int? LocalPort { get; }

    /// <summary>Gets whether this computer holds a device token for the host.</summary>
    public bool Paired { get; }

    /// <summary>Gets the error code behind a reconnect or a stop, else null.</summary>
    public string? Code { get; }

    /// <summary>Gets that error's text, else null.</summary>
    public string? Reason { get; }

    /// <summary>This row with a keeper's newer state: its target and pairing stay as they were.</summary>
    /// <param name="phase">The new phase.</param>
    /// <param name="localPort">The new port, or null.</param>
    /// <param name="code">The new code, or null.</param>
    /// <param name="reason">The new reason, or null.</param>
    /// <returns>The updated row.</returns>
    public RemoteHostRow WithState(RemoteHostPhase phase, int? localPort, string? code, string? reason) =>
        new(Host, phase, Target, localPort, Paired || phase == RemoteHostPhase.Connected, code, reason);
}
