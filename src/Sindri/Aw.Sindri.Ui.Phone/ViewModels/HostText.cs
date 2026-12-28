using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// Reads what people paste in the Host field: 'joi@mac.local', 'ssh joi@mac.local -p 2222', 'ssh://joi@mac.local:2222'. Anything else,
/// an ssh option it doesn't know and an address with a password in it included, is null: the field keeps it as typed.
/// </summary>
internal static class HostText
{
    private const string Scheme = "ssh://";
    private const string Program = "ssh";
    private const int MaxPort = 65535;

    /// <summary>Reads one text.</summary>
    /// <param name="text">What is in the field.</param>
    /// <returns>The parts, or null when it isn't an address with more than a host in it.</returns>
    internal static HostParts? Read(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return Address(trimmed[Scheme.Length..].TrimEnd('/'));
        }

        var words = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words switch
        {
            [var first, .. var rest] when rest.Length > 0 && first.Equals(Program, StringComparison.OrdinalIgnoreCase) => Command(rest),
            [var only] when Address(only) is { } parts && (parts.User is not null || parts.Port is not null) => parts,
            _ => null,
        };
    }

    /// <summary>Whether a text can be a host: a name or an address, and nothing around it.</summary>
    /// <param name="host">The text.</param>
    /// <returns>True when it can.</returns>
    internal static bool IsHost(string host) =>
        host.Length > 0 && host[0] != '-'
        && (IsV6(host) || host.All(static c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_'));

    /// <summary>Reads a port.</summary>
    /// <param name="text">The text.</param>
    /// <returns>1 to 65535, or null.</returns>
    internal static int? Port(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is > 0 and <= MaxPort ? port : null;

    private static bool IsV6(string host) => IPAddress.TryParse(host, out var address) && address.AddressFamily == AddressFamily.InterNetworkV6;

    // 'ssh' with the two options that name a part, in any order around the address; one more word or option and it is left alone.
    private static HostParts? Command(string[] words)
    {
        var rest = new Queue<string>(words);
        var addresses = new List<HostParts?>();
        var (user, port) = ((string?)null, (int?)null);
        while (rest.TryDequeue(out var word))
        {
            if (word[0] != '-')
            {
                addresses.Add(Address(word));
            }
            else if (!Option(word, rest, ref user, ref port))
            {
                return null;
            }
        }

        return addresses is [{ } only] ? only with { User = only.User ?? user, Port = port ?? only.Port } : null;
    }

    // The value is in the same word ('-p2222') or is the next one.
    private static bool Option(string word, Queue<string> rest, ref string? user, ref int? port)
    {
        var value = word.Length > 2 ? word[2..] : rest.TryDequeue(out var next) ? next : string.Empty;
        if (word.StartsWith("-p", StringComparison.Ordinal))
        {
            port = Port(value);
            return port is not null;
        }

        user = value;
        return word.StartsWith("-l", StringComparison.Ordinal) && value.Length > 0;
    }

    // 'user@host', 'host:port', '[v6]:port' and their mixes.
    private static HostParts? Address(string text)
    {
        var at = text.LastIndexOf('@');
        var user = at < 0 ? null : text[..at];
        var rest = text[(at + 1)..];
        if (user is not null && (user.Length == 0 || user.AsSpan().IndexOfAny(":@/") >= 0))
        {
            return null;
        }

        var (host, port) = Split(rest);
        if (!IsHost(host) || (port is not null && Port(port) is null))
        {
            return null;
        }

        return new HostParts(host, user, port is null ? null : Port(port));
    }

    private static (string Host, string? Port) Split(string text)
    {
        var close = text.IndexOf(']', StringComparison.Ordinal);
        if (text.StartsWith('[') && close > 0)
        {
            return (text[1..close], text.Length == close + 1 ? null : text[(close + 1)..].TrimStart(':'));
        }

        var colon = text.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 || IsV6(text) ? (text, null) : (text[..colon], text[(colon + 1)..]);
    }
}
