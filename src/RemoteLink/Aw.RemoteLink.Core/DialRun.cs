namespace Aw.RemoteLink.Core;

/// <summary>What one dial has learned so far; the steps of the dial read and add to it.</summary>
internal sealed class DialRun(ISshSession session, DialPlan plan, StoredLink stored, int round)
{
    /// <summary>Gets the session the dial runs on.</summary>
    internal ISshSession Session { get; } = session;

    /// <summary>Gets what this dial may do.</summary>
    internal DialPlan Plan { get; } = plan;

    /// <summary>Gets what the phone had stored when the dial began.</summary>
    internal StoredLink Stored { get; } = stored;

    /// <summary>Gets the <see cref="LinkStateBox.Round"/> the dial began in.</summary>
    internal int Round { get; } = round;

    /// <summary>Gets or sets the install id the computer's status named.</summary>
    internal InstallId Install { get; set; }

    /// <summary>Gets or sets the Sindri's remote port on the computer.</summary>
    internal int RemotePort { get; set; }

    /// <summary>Gets or sets the forward, once it is open.</summary>
    internal ISshForward? Forward { get; set; }

    /// <summary>Gets or sets the credential in use, once there is one.</summary>
    internal DeviceCredential? Credential { get; set; }
}
