namespace Aw.Sindri.Host.Commands;

/// <summary>A parsed 'sindri remote …' line.</summary>
/// <param name="Verb">status, on, off, pair or revoke.</param>
/// <param name="Device">The device id for revoke; null otherwise.</param>
/// <param name="Json">Whether --json was given.</param>
internal sealed record RemoteVerbLine(string Verb, string? Device, bool Json)
{
    /// <summary>Gets a value indicating whether the verb changes something: only the owner runs it, and it may start the control plane.</summary>
    internal bool OwnerWrite => !string.Equals(Verb, "status", StringComparison.Ordinal);

    /// <summary>Parses the words after 'sindri'.</summary>
    /// <param name="words">The command line, 'remote' first.</param>
    /// <returns>The line, or null when it isn't one of the five forms.</returns>
    internal static RemoteVerbLine? Parse(string[] words)
    {
        ArgumentNullException.ThrowIfNull(words);
        return words switch
        {
            ["remote", "status" or "on" or "off" or "pair", .. var rest] => Flags(words[1], device: null, rest),
            ["remote", "revoke", var device, .. var rest] when !device.StartsWith("--", StringComparison.Ordinal) => Flags("revoke", device, rest),
            _ => null,
        };
    }

    private static RemoteVerbLine? Flags(string verb, string? device, string[] rest) => rest switch
    {
        [] => new RemoteVerbLine(verb, device, Json: false),
        ["--json"] => new RemoteVerbLine(verb, device, Json: true),
        _ => null,
    };
}
