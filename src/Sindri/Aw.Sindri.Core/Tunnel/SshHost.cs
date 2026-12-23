using Aw.Kernel;

namespace Aw.Sindri.Core.Tunnel;

/// <summary>
/// An ssh destination as the person names it: an alias of their ssh config, a host name, or user@host. It is one argv element after '--', never part of a shell
/// string, and it names the host's folder in the store, so it holds only letters, digits, '.', '_', '@' and '-'. A port or an IPv6 address needs an alias.
/// </summary>
public sealed record SshHost
{
    private const int Longest = 253;

    private SshHost(string value)
    {
        Value = value;
    }

    /// <summary>Gets the destination text.</summary>
    public string Value { get; }

    /// <summary>Reads a destination.</summary>
    /// <param name="text">What the person typed or picked.</param>
    /// <returns>The host, or SND-CLI-003 when ssh could read it as an option or it has a character the store can't name a folder with.</returns>
    public static Result<SshHost> Parse(string? text)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > Longest)
        {
            return SindriErrors.InvalidInput.With("an ssh host is 1 to 253 characters (an alias of your ssh config, a host name, or user@host)");
        }

        if (trimmed[0] is '-' or '.' or '@')
        {
            return SindriErrors.InvalidInput.With($"'{trimmed}' can't be an ssh host: it starts with '{trimmed[0]}'");
        }

        return trimmed.All(Allowed)
            ? new SshHost(trimmed)
            : SindriErrors.InvalidInput.With("an ssh host holds letters, digits, '.', '_', '@' and '-' only (fix: give a port or an IPv6 address an alias in your ssh config)");
    }

    /// <inheritdoc />
    public override string ToString() => Value;

    private static bool Allowed(char c) => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '@' or '-';
}
