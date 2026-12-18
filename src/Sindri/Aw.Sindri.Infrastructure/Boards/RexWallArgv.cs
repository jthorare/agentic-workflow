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

    /// <summary>`rex new &lt;session&gt; --cwd &lt;cwd&gt; --json -- &lt;argv...&gt;`: creates the Wall session with its first pane.</summary>
    internal static string[] NewSession(string session, string cwd, IReadOnlyList<string> command) =>
        [.. _common, "new", session, "--cwd", cwd, "--json", "--", .. command];

    /// <summary>`rex split -s &lt;session&gt; [-b &lt;anchor&gt;] --split=right --ratio &lt;pct&gt; --cwd &lt;cwd&gt; --json -- &lt;argv...&gt;`: adds one horizontal column.</summary>
    internal static string[] SplitRight(string session, string? anchorBlock, int ratioPercent, string cwd, IReadOnlyList<string> command) =>
        anchorBlock is { Length: > 0 }
            ? [.. _common, "split", "-s", session, "-b", anchorBlock, "--split=right", "--ratio", ratioPercent.ToString(CultureInfo.InvariantCulture), "--cwd", cwd, "--json", "--", .. command]
            : [.. _common, "split", "-s", session, "--split=right", "--ratio", ratioPercent.ToString(CultureInfo.InvariantCulture), "--cwd", cwd, "--json", "--", .. command];
}
