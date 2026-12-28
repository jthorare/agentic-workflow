using System.Globalization;
using System.Text;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The tmux calls a control client makes. Typed text becomes hex, so none of it can be read as a command, and no line is ever empty: tmux
/// detaches the client on an empty line.
/// </summary>
internal static class TmuxControlCommand
{
    private const int BytesPerLine = 256;

    /// <summary>The arguments after 'tmux -L &lt;socket&gt;' that attach a control client which leaves the window's size and, with '-E', the session's environment alone.</summary>
    /// <param name="session">The session name.</param>
    /// <returns>The arguments.</returns>
    public static IReadOnlyList<string> Attach(string session) => ["-u", "-C", "attach-session", "-E", "-f", "ignore-size,pause-after=5", "-t", "=" + session];

    /// <summary>The calls that type <paramref name="text"/> as its UTF-8 bytes, in order.</summary>
    /// <param name="pane">The pane id.</param>
    /// <param name="text">What was typed.</param>
    /// <returns>No call for empty text.</returns>
    public static IReadOnlyList<IReadOnlyList<string>> Type(string pane, string text) =>
        [.. Encoding.UTF8.GetBytes(text).Chunk(BytesPerLine).Select(chunk => (string[])["send-keys", "-t", pane, "-H", .. chunk.Select(static b => b.ToString("x2", CultureInfo.InvariantCulture))])];

    /// <summary>
    /// The call that returns a pane to its live screen, a no-op when it is there. It goes in the same write as what is typed after it, so no key ever
    /// reaches copy mode's bindings: one that opens a prompt would open it on a control client, and hold up that client.
    /// </summary>
    /// <param name="pane">The pane id.</param>
    /// <returns>The arguments.</returns>
    public static IReadOnlyList<string> LeaveMode(string pane) => ["copy-mode", "-q", "-t", pane];

    /// <summary>The call that sends a key only when the pane shows its live screen, decided by tmux as it sends: for input that must not leave copy mode.</summary>
    /// <param name="send">The 'send-keys' call, with a key name or hex bytes: its words are joined into one command.</param>
    /// <returns>The arguments.</returns>
    public static IReadOnlyList<string> WhileLive(IReadOnlyList<string> send) => ["if-shell", "-F", "-t", send[2], "#{pane_in_mode}", string.Empty, string.Join(' ', send)];

    /// <summary>The call that lets a paused pane send again.</summary>
    /// <param name="pane">The pane id.</param>
    /// <returns>The arguments.</returns>
    public static IReadOnlyList<string> Continue(string pane) => ["refresh-client", "-A", pane + ":continue"];
}
