using System.Globalization;

namespace Aw.Sindri.Infrastructure.Boards;

/// <summary>
/// Argument lists for direct horizontal Rex Wall sync (`ls`, `kill`, `new`, `split`; boards spec PR 12).
/// Every session/block id is validated by <see cref="Core.Sessions.RexBlockId"/> before reaching here.
/// </summary>
internal static class RexWallArgv
{
    private static readonly string[] _common = ["--autostart=false", "--timeout", "3s"];

    /// <summary>`rex ls --json`: lists sessions with their session_id and label.</summary>
    internal static string[] ListSessions() => [.. _common, "ls", "--json"];

    /// <summary>`rex kill &lt;session&gt;`: removes a Rex session (used on `--rebuild`).</summary>
    internal static string[] KillSession(string session) => [.. _common, "kill", session];

    /// <summary>`rex new &lt;session&gt; --cwd &lt;cwd&gt; --json`: creates an empty Wall session (for consolidating native Rex blocks).</summary>
    internal static string[] NewEmptySession(string session, string cwd) =>
        [.. _common, "new", session, "--cwd", cwd, "--json"];

    /// <summary>`rex new &lt;session&gt; --cwd &lt;cwd&gt; --json -- &lt;argv...&gt;`: creates the Wall session with its first pane.</summary>
    internal static string[] NewSession(string session, string cwd, IReadOnlyList<string> command) =>
        [.. _common, "new", session, "--cwd", cwd, "--json", "--", .. command];

    /// <summary>`rex window move -s &lt;src&gt; &lt;window&gt; --to &lt;dst&gt;`: moves a live window and its running blocks into the Wall session.</summary>
    internal static string[] MoveWindowToSession(string sourceSession, string windowId, string targetSession) =>
        [.. _common, "window", "move", "-s", sourceSession, windowId, "--to", targetSession];

    /// <summary>`rex window new -s &lt;session&gt; --focus=false --json`: makes a window with one shell block, the anchor a restore pulls a block out of a shared window onto, without taking focus.</summary>
    internal static string[] NewWindow(string session) => [.. _common, "window", "new", "-s", session, "--focus=false", "--json"];

    /// <summary>`rex block move -s &lt;session&gt; &lt;block&gt; &lt;dir&gt; &lt;anchor&gt; --ratio &lt;pct&gt;`: tiles a live block next to an anchor block.</summary>
    internal static string[] MoveBlock(string session, string blockId, string direction, string anchorBlockId, int ratioPercent) =>
        [.. _common, "block", "move", "-s", session, blockId, direction, anchorBlockId, "--ratio", ratioPercent.ToString(CultureInfo.InvariantCulture)];

    /// <summary>`rex block close -s &lt;session&gt; &lt;block&gt;`: removes the empty placeholder shell block created by `rex new`.</summary>
    internal static string[] CloseBlock(string session, string blockId) =>
        [.. _common, "block", "close", "-s", session, blockId];

    /// <summary>`rex split -s &lt;session&gt; [-b &lt;anchor&gt;] --split=right --ratio &lt;pct&gt; --cwd &lt;cwd&gt; --json -- &lt;argv...&gt;`: adds one horizontal column.</summary>
    internal static string[] SplitRight(string session, string? anchorBlock, int ratioPercent, string cwd, IReadOnlyList<string> command) =>
        anchorBlock is { Length: > 0 }
            ? [.. _common, "split", "-s", session, "-b", anchorBlock, "--split=right", "--ratio", ratioPercent.ToString(CultureInfo.InvariantCulture), "--cwd", cwd, "--json", "--", .. command]
            : [.. _common, "split", "-s", session, "--split=right", "--ratio", ratioPercent.ToString(CultureInfo.InvariantCulture), "--cwd", cwd, "--json", "--", .. command];
}
