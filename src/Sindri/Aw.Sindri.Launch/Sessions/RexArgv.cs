namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// Every session-level argument list Sindri gives the `rex` CLI, in one place. Each starts with --autostart=false (Sindri never starts a Rex server) and --timeout 3s. A block or session id
/// has passed <see cref="Core.Sessions.RexBlockId"/> before it gets here, so it is never a flag. Verified live against `rex 1.0.1` (boards spec D6 &amp; live Rex wall).
/// </summary>
internal static class RexArgv
{
    private static readonly string[] _common = ["--autostart=false", "--timeout", "3s"];

    /// <summary>`rex version`: the probe that a Rex server answers.</summary>
    internal static string[] Version() => [.. _common, "version"];

    /// <summary>`rex api call server.status`: names the sockets the server listens on.</summary>
    internal static string[] ServerStatus() => [.. _common, "api", "call", "server.status"];

    /// <summary>`rex ls --json`: lists sessions with their session_id and label.</summary>
    internal static string[] ListSessions() => [.. _common, "ls", "--json"];

    /// <summary>`rex client ls --json`: lists connected Rex clients so a new session can be selected in the desktop app.</summary>
    internal static string[] ListClients() => [.. _common, "client", "ls", "--json"];

    /// <summary>`rex client ls -s &lt;session&gt; --json`: the clients that have that session attached.</summary>
    internal static string[] ListSessionClients(string session) => [.. _common, "client", "ls", "-s", session, "--json"];

    /// <summary>`rex block ls -s &lt;session&gt; --json`: lists the blocks of one Rex session.</summary>
    internal static string[] ListSessionBlocks(string session) => [.. _common, "block", "ls", "-s", session, "--json"];

    /// <summary>`rex kill &lt;session&gt;`: removes a dead or empty Rex session before recreating it.</summary>
    internal static string[] KillSession(string session) => [.. _common, "kill", session];

    /// <summary>`rex new &lt;label&gt; --json -- &lt;argv...&gt;`: creates a Rex session running one command.</summary>
    internal static string[] NewSession(string label, IReadOnlyList<string> command) => [.. _common, "new", label, "--json", "--", .. command];

    /// <summary>`rex block ls -A --short=false`: lists every block with its session across all sessions (needed when Sindri runs headless outside any Rex session).</summary>
    internal static string[] ListAllBlocks() => [.. _common, "block", "ls", "-A", "--short=false"];

    /// <summary>`rex block inspect &lt;block&gt; --json`: the block's facts in the default session.</summary>
    internal static string[] Inspect(string block) => [.. _common, "block", "inspect", block, "--json"];

    /// <summary>`rex block inspect -s &lt;session&gt; &lt;block&gt; --json`: the block's facts in a specific session.</summary>
    internal static string[] InspectInSession(string session, string block) => [.. _common, "block", "inspect", "-s", session, block, "--json"];

    /// <summary>`rex block ls -s &lt;session&gt; -w &lt;window&gt; --json`: the blocks that share one window (the Rex Wall counts them before it moves a window).</summary>
    internal static string[] ListWindowBlocks(string session, string window) => [.. _common, "block", "ls", "-s", session, "-w", window, "--json"];

    /// <summary>`rex focus -s &lt;session&gt; &lt;block&gt;`: focuses a block inside its Rex session (positional target, no `-b` flag).</summary>
    internal static string[] Focus(string session, string block) => [.. _common, "focus", "-s", session, block];

    /// <summary>`rex -C &lt;client&gt; do client.window.new`: opens a new workspace window on the Rex desktop app client.</summary>
    internal static string[] NewWindow(string client) => [.. _common, "-C", client, "do", "client.window.new"];

    /// <summary>`rex -C &lt;client&gt; do session.select session_id=&lt;session&gt; [window_id=&lt;window&gt;]`: switches the Rex desktop app client to that session.</summary>
    internal static string[] SelectSession(string client, string session, string? window) =>
        window is { Length: > 0 }
            ? [.. _common, "-C", client, "do", "session.select", "session_id=" + session, "window_id=" + window]
            : [.. _common, "-C", client, "do", "session.select", "session_id=" + session];

    /// <summary>`rex capture -s &lt;session&gt; -b &lt;block&gt; --format=vt --trim`: captures the live terminal screen with ANSI SGR colors preserved.</summary>
    internal static string[] Capture(string session, string block) => [.. _common, "capture", "-s", session, "-b", block, "--format=vt", "--trim"];

    /// <summary>`rex send -s &lt;session&gt; -b &lt;block&gt;`: types text from standard input, so typed text is never an argument and can't be read as a flag.</summary>
    internal static string[] Send(string session, string block) => [.. _common, "send", "-s", session, "-b", block];

    /// <summary>`rex send-key -s &lt;session&gt; -b &lt;block&gt; &lt;key&gt;`: one named key translated from <see cref="Core.Launch.TerminalKeys"/> to Rex key syntax.</summary>
    internal static string[] SendKey(string session, string block, string key) => [.. _common, "send-key", "-s", session, "-b", block, MapKey(key)];

    /// <summary>Maps tmux-style <see cref="Core.Launch.TerminalKeys"/> names (`Enter`, `C-c`, `BTab`, ...) to Rex `send-key` syntax (`enter`, `ctrl+c`, `shift+tab`, ...).</summary>
    internal static string MapKey(string key) => key switch
    {
        "Enter" => "enter",
        "Escape" => "escape",
        "Tab" => "tab",
        "BTab" => "shift+tab",
        "BSpace" => "backspace",
        "DC" => "delete",
        "Up" => "up",
        "Down" => "down",
        "Left" => "left",
        "Right" => "right",
        "Home" => "home",
        "End" => "end",
        "PageUp" => "pageup",
        "PageDown" => "pagedown",
        _ when key.Length == 3 && key.StartsWith("C-", StringComparison.Ordinal) => "ctrl+" + key[2],
        _ when key.Length == 3 && key.StartsWith("M-", StringComparison.Ordinal) => "alt+" + key[2],
        _ => key.ToLowerInvariant(),
    };
}
