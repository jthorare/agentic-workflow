using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// One command line for a control client. It exists only for a call <see cref="TmuxAllowlist"/> takes, so that list stays the one guard on what
/// Sindri runs on a tmux server, over a pipe as much as in a spawn.
/// </summary>
internal sealed partial class TmuxControlLine
{
    private TmuxControlLine(string text) => Text = text;

    public string Text { get; }

    /// <summary>The line for a tmux call, or null when the list refuses it or an argument can't be quoted.</summary>
    /// <param name="list">The list the socket's owner decides.</param>
    /// <param name="args">The verb and its arguments.</param>
    /// <returns>The line, or null.</returns>
    public static TmuxControlLine? From(TmuxList list, IReadOnlyList<string> args) =>
        TmuxAllowlist.Check(list, args).IsSuccess && args.All(Quotable) ? new(string.Join(' ', args.Select(Quoted))) : null;

    private static bool Quotable(string arg) => Bare.IsMatch(arg) || (arg.AsSpan().IndexOfAny('\'', '\n', '\r') < 0);

    private static string Quoted(string arg) => Bare.IsMatch(arg) ? arg : "'" + arg + "'";

    [GeneratedRegex(@"^[A-Za-z0-9%_=:.,-]+\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Bare { get; }
}

/// <summary>
/// The tmux calls a control client makes. Typed text becomes hex, so none of it can be read as a command, and no line is ever empty: tmux
/// detaches the client on an empty line.
/// </summary>
internal static class TmuxControlCommand
{
    private const int BytesPerLine = 256;

    /// <summary>The arguments after 'tmux -L &lt;socket&gt;' that attach a control client which leaves the window's size alone.</summary>
    /// <param name="session">The session name.</param>
    /// <returns>The arguments.</returns>
    public static IReadOnlyList<string> Attach(string session) => ["-u", "-C", "attach-session", "-f", "ignore-size,pause-after=5", "-t", "=" + session];

    /// <summary>The calls that type <paramref name="text"/> as its UTF-8 bytes, in order.</summary>
    /// <param name="pane">The pane id.</param>
    /// <param name="text">What was typed.</param>
    /// <returns>No call for empty text.</returns>
    public static IReadOnlyList<IReadOnlyList<string>> Type(string pane, string text) =>
        [.. Encoding.UTF8.GetBytes(text).Chunk(BytesPerLine).Select(chunk => (string[])["send-keys", "-t", pane, "-H", .. chunk.Select(static b => b.ToString("x2", CultureInfo.InvariantCulture))])];

    /// <summary>The call that lets a paused pane send again.</summary>
    /// <param name="pane">The pane id.</param>
    /// <returns>The arguments.</returns>
    public static IReadOnlyList<string> Continue(string pane) => ["refresh-client", "-A", pane + ":continue"];
}
