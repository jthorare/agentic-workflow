using System.Globalization;

namespace Aw.RemoteLink.Core;

/// <summary>What the person is asked to trust: the key the computer showed, and, when a key was pinned before, the one it replaces.</summary>
/// <param name="Type">The key type as ssh names it, such as <c>ssh-ed25519</c>.</param>
/// <param name="Sha256">The SHA-256 fingerprint, base64 without padding: the text after <c>SHA256:</c> in <c>ssh-keygen -lf</c>.</param>
/// <param name="Bits">The key size in bits.</param>
/// <param name="IsChanged">True when another key was pinned for this computer before.</param>
/// <param name="OldType">The pinned key's type when <paramref name="IsChanged"/>.</param>
/// <param name="OldSha256">The pinned key's fingerprint when <paramref name="IsChanged"/>.</param>
public sealed record HostKeySeen(string Type, string Sha256, int Bits, bool IsChanged, string? OldType = null, string? OldSha256 = null)
{
    /// <summary>Makes the question from the key the computer showed. Both texts come from a remote machine, so they are cleaned first.</summary>
    /// <param name="offer">The key the computer showed.</param>
    /// <param name="pin">The pinned key, or null.</param>
    /// <returns>What the person sees.</returns>
    public static HostKeySeen From(HostKeyOffer offer, HostKeyPin? pin)
    {
        ArgumentNullException.ThrowIfNull(offer);
        var changed = pin is not null && HostKeyRule.Decide(pin, offer) == HostKeyVerdict.Changed;
        return new HostKeySeen(LinkRules.Clean(offer.Type), LinkRules.Clean(offer.Sha256), offer.Bits, changed, changed ? pin?.Type : null, changed ? pin?.Sha256 : null);
    }

    /// <summary>The key as <c>ssh-keygen -lf</c> prints it, for example <c>256 SHA256:abc... (ED25519)</c>.</summary>
    /// <returns>The line.</returns>
    public string KeygenLine() => string.Create(CultureInfo.InvariantCulture, $"{Bits} SHA256:{Sha256} ({Short(Type)})");

    private static string Short(string type)
    {
        if (type.StartsWith("ecdsa-", StringComparison.Ordinal))
        {
            return "ECDSA";
        }

        return (type.StartsWith("ssh-", StringComparison.Ordinal) ? type[4..] : type).ToUpperInvariant();
    }
}
