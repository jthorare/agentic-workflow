using System.Globalization;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Launch;

/// <summary>
/// The tmux buffer of one paste (boards spec PR 4): 'sindri-paste-&lt;12 hex digits&gt;', random for each paste. Buffers belong to a tmux server, so two pastes on one server
/// that shared a name (two panes, or two sockets on one pane) could paste each other's text.
/// </summary>
public static partial class TmuxPasteBuffer
{
    /// <summary>The start of every buffer name.</summary>
    public const string Prefix = "sindri-paste-";

    /// <summary>The buffer name of one paste.</summary>
    /// <param name="random">A random number the caller makes for this paste; its low 48 bits are used.</param>
    /// <returns>'sindri-paste-' and 12 lower-case hex digits.</returns>
    public static string Name(ulong random) => string.Create(CultureInfo.InvariantCulture, $"{Prefix}{random & 0xFFFF_FFFF_FFFF:x12}");

    /// <summary>True when <paramref name="name"/> has the shape <see cref="Name"/> makes: the only buffers the allowlist lets Sindri load, paste and delete.</summary>
    /// <param name="name">The buffer name, or null.</param>
    /// <returns>Whether it is the buffer of a paste.</returns>
    public static bool IsName(string? name) => name is not null && Shape.IsMatch(name);

    [GeneratedRegex("^sindri-paste-[0-9a-f]{12}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Shape { get; }
}
