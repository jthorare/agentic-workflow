using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The question about the computer's host key. Nothing secret was sent before it, and nothing is until the person trusts the key.</summary>
internal sealed class FingerprintViewModel : ObservableObject
{
    private const int GroupLength = 8;

    /// <summary>The screen.</summary>
    /// <param name="computer">Which computer.</param>
    /// <param name="seen">The key it showed.</param>
    /// <param name="trust">What trusting does.</param>
    /// <param name="stop">What stopping does.</param>
    internal FingerprintViewModel(Computer computer, HostKeySeen seen, Func<Task> trust, Func<Task> stop)
    {
        (Host, Seen) = (computer.Host, seen);
        (Trust, Stop) = (new PhoneCommand(trust), new PhoneCommand(stop));
    }

    /// <summary>Gets the key the screen asks about.</summary>
    internal HostKeySeen Seen { get; }

    /// <summary>Gets the host.</summary>
    public string Host { get; }

    /// <summary>Gets a value indicating whether another key was trusted before.</summary>
    public bool IsChanged => Seen.IsChanged;

    /// <summary>Gets the first sentence.</summary>
    public string Intro => IsChanged
        ? $"{Host} shows another fingerprint than the one this phone trusted. Trust it only if you know why it changed, such as a reinstall."
        : $"First time connecting to {Host}. Make sure this is your computer: its fingerprint must match.";

    /// <summary>Gets the new key's label.</summary>
    public string Label => IsChanged ? $"Now ({Short(Seen.Type)})" : $"Fingerprint ({Short(Seen.Type)})";

    /// <summary>Gets the new fingerprint in groups of eight.</summary>
    public string Fingerprint => Grouped(Seen.Sha256);

    /// <summary>Gets the trusted key's label.</summary>
    public string OldLabel => $"Trusted before ({Short(Seen.OldType ?? string.Empty)})";

    /// <summary>Gets the trusted fingerprint in groups of eight, or null.</summary>
    public string? OldFingerprint => Seen.OldSha256 is { } old ? Grouped(old) : null;

    /// <summary>Gets the command that prints it on the computer.</summary>
    public string Command => $"ssh-keygen -lf /etc/ssh/ssh_host_{Short(Seen.Type).ToLowerInvariant()}_key.pub";

    /// <summary>Gets what 'It matches' does.</summary>
    public PhoneCommand Trust { get; }

    /// <summary>Gets what 'Doesn't match' does.</summary>
    public PhoneCommand Stop { get; }

    private static string Short(string type) => type switch
    {
        _ when type.StartsWith("ecdsa-", StringComparison.Ordinal) => "ECDSA",
        _ when type.StartsWith("ssh-", StringComparison.Ordinal) => type[4..].ToUpperInvariant(),
        _ => type.ToUpperInvariant(),
    };

    private static string Grouped(string sha256) => "SHA256: " + string.Join(' ', sha256.Chunk(GroupLength).Select(static c => new string(c)));
}
