namespace Aw.RemoteLink.Core;

/// <summary>What this phone keeps for one computer. The credential and the paired install belong together: a new pin for another key drops both.</summary>
/// <param name="Pin">The trusted host key, or null before the first trust.</param>
/// <param name="Credential">The credential the computer's Sindri gave this phone, or null before pairing.</param>
/// <param name="Paired">The install and device the credential belongs to, or null before pairing.</param>
public sealed record StoredLink(HostKeyPin? Pin = null, DeviceCredential? Credential = null, PairedInstall? Paired = null)
{
    /// <summary>Gets what a computer has before anything is stored.</summary>
    public static StoredLink Empty { get; } = new();
}
