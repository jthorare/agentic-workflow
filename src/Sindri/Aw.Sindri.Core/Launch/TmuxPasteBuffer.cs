using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Launch;

/// <summary>
/// The tmux paste buffer of one pane (boards spec PR 4): 'sindri-paste-&lt;hash&gt;', where the hash is 12 hex digits of the SHA-256 of the pane's socket, session and
/// pane id. Buffers belong to a tmux server, so two panes on one server that pasted through one shared name could paste each other's text.
/// </summary>
public static partial class TmuxPasteBuffer
{
    /// <summary>The start of every buffer name.</summary>
    public const string Prefix = "sindri-paste-";

    /// <summary>The buffer name of a pane.</summary>
    /// <param name="target">The pane.</param>
    /// <returns>'sindri-paste-' and 12 lower-case hex digits.</returns>
    public static string Name(TerminalTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(target.Socket + "\n" + target.Session + "\n" + target.Pane));
        return Prefix + Convert.ToHexStringLower(hash, 0, 6);
    }

    /// <summary>True when <paramref name="name"/> has the shape <see cref="Name"/> makes: the only buffers the allowlist lets Sindri load and paste.</summary>
    /// <param name="name">The buffer name, or null.</param>
    /// <returns>Whether it is a pane's paste buffer.</returns>
    public static bool IsName(string? name) => name is not null && Shape.IsMatch(name);

    [GeneratedRegex("^sindri-paste-[0-9a-f]{12}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Shape { get; }
}
