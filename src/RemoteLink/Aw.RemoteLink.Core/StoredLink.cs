namespace Aw.RemoteLink.Core;

/// <summary>What this phone keeps for one computer. The credential and the paired install belong together: a new pin for another key drops both.</summary>
/// <param name="Pin">The trusted host key, or null before the first trust.</param>
/// <param name="Credential">The credential the computer's Sindri gave this phone, or null before pairing.</param>
/// <param name="Paired">The install and device the credential belongs to, or null before pairing.</param>
public sealed record StoredLink(HostKeyPin? Pin = null, DeviceCredential? Credential = null, PairedInstall? Paired = null)
{
    /// <summary>Gets what a computer has before anything is stored.</summary>
    public static StoredLink Empty { get; } = new();

    /// <summary>
    /// Gets what a store gives when something is kept for a computer and it can't be read. It is never <see cref="Empty"/>: that would take a new fingerprint as
    /// the first one. The link dials nothing until the person asks to check the fingerprint again.
    /// </summary>
    public static StoredLink Unreadable { get; } = new() { IsUnreadable = true };

    /// <summary>Gets a value indicating whether something is kept and can't be read.</summary>
    public bool IsUnreadable { get; init; }
}
