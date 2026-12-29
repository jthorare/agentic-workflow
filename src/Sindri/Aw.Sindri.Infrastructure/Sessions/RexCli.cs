using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// Runs the `rex` CLI for <see cref="RexCliSessions"/> (Open in Rex) and <see cref="RexTerminalPaneSource"/> (the embedded pane). `rex` is found on a safe PATH (absolute
/// entries only, then the system folders), never on a relative or empty entry or the repo's, and run by its full path with the same PATH. The argument lists come from <see cref="RexArgv"/>.
/// </summary>
/// <param name="runner">Runs `rex`.</param>
/// <param name="environment">Reads an environment variable (PATH).</param>
/// <param name="systemFolders">The folders after the inherited PATH; null: <see cref="SystemFolders"/> (a test passes none).</param>
internal sealed class RexCli(IToolRunner runner, Func<string, string?> environment, IReadOnlyList<string>? systemFolders = null)
{
    internal static readonly string[] SystemFolders = ["/usr/local/bin", "/opt/homebrew/bin", "/usr/bin", "/bin"];
    private static readonly TimeSpan _callTimeout = TimeSpan.FromSeconds(5);

    /// <summary>The PATH `rex` is looked up on and run with: the absolute entries of <paramref name="inherited"/> without a '.' or '..' step, then the system folders; no relative, empty or duplicate entry.</summary>
    /// <param name="inherited">This process's PATH, or null.</param>
    /// <param name="system">The folders that follow it; null: <see cref="SystemFolders"/>.</param>
    /// <returns>The folders, in order.</returns>
    internal static IReadOnlyList<string> SafePath(string? inherited, IReadOnlyList<string>? system = null)
    {
        var folders = new List<string>();
        foreach (var entry in (inherited ?? string.Empty).Split(Path.PathSeparator).Concat(system ?? SystemFolders))
        {
            if (entry.Length > 0 && Path.IsPathRooted(entry) && !entry.Split('/', '\\').Contains("..", StringComparer.Ordinal) && !folders.Contains(entry, StringComparer.Ordinal))
            {
                folders.Add(entry);
            }
        }

        return folders;
    }

    /// <summary>Finds `rex` on the safe PATH; null when it is not installed. The answer is kept by the caller for its calls, so one operation runs one binary.</summary>
    /// <returns>The binary and the PATH it runs with, or null.</returns>
    internal RexBinary? Locate()
    {
        var path = SafePath(environment("PATH"), systemFolders);
        var rex = path.Select(static folder => Path.Combine(folder, "rex")).FirstOrDefault(static candidate => File.Exists(candidate));
        return rex is null ? null : new RexBinary(rex, new ToolRunOptions(Environment: new Dictionary<string, string?>(StringComparer.Ordinal) { ["PATH"] = string.Join(Path.PathSeparator, path) }));
    }

    /// <summary>Standard output when `rex` ran and exited 0, else null.</summary>
    /// <param name="rex">The binary from <see cref="Locate"/>.</param>
    /// <param name="arguments">An argument list from <see cref="RexArgv"/>.</param>
    /// <param name="standardInput">Text for the tool's standard input (typed text), or null for none.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <param name="atMost">A shorter limit than the usual 5 s, or null.</param>
    /// <returns>What it printed, or null when it failed, timed out or was cancelled.</returns>
    internal string? Call(RexBinary rex, string[] arguments, string? standardInput, CancellationToken cancellationToken, TimeSpan? atMost = null)
    {
        var run = Run(rex, arguments, standardInput, cancellationToken, atMost);
        return run is { Outcome: ToolOutcome.Exited, ExitCode: 0 } ? run.Output : null;
    }

    /// <summary>Runs `rex` and gives the whole ending, for a caller that says why it failed.</summary>
    /// <param name="rex">The binary from <see cref="Locate"/>.</param>
    /// <param name="arguments">An argument list from <see cref="RexArgv"/>.</param>
    /// <param name="standardInput">Text for the tool's standard input, or null for none.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <param name="atMost">A shorter limit than the usual 5 s, or null.</param>
    /// <returns>The run.</returns>
    internal ToolRun Run(RexBinary rex, string[] arguments, string? standardInput, CancellationToken cancellationToken, TimeSpan? atMost = null)
    {
        var options = standardInput is null ? rex.Options : rex.Options with { StandardInput = standardInput };
        return runner.Run(rex.File, arguments, atMost < _callTimeout ? atMost.Value : _callTimeout, options, cancellationToken);
    }

    /// <summary>The whole run, for a caller that has to tell a timeout from a failure.</summary>
    /// <param name="rex">The binary.</param>
    /// <param name="arguments">An argument list.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>How it ran.</returns>
    internal ToolRun Ask(RexBinary rex, string[] arguments, CancellationToken cancellationToken) =>
        runner.Run(rex.File, arguments, _callTimeout, rex.Options, cancellationToken);

    /// <summary>True when a Rex server answered `rex version` with some text.</summary>
    /// <param name="rex">The binary.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <param name="atMost">A shorter limit than the usual 5 s, or null.</param>
    /// <returns>Whether Rex answers.</returns>
    internal bool Answers(RexBinary rex, CancellationToken cancellationToken, TimeSpan? atMost = null) =>
        Call(rex, RexArgv.Version(), standardInput: null, cancellationToken, atMost) is { } probe && probe.Trim().Length > 0;

    /// <summary>The Unix socket of the running Rex server, or null when it names none.</summary>
    /// <param name="rex">The binary.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The socket's path, or null.</returns>
    internal string? ControlSocket(RexBinary rex, CancellationToken cancellationToken)
    {
        if (Call(rex, RexArgv.ServerStatus(), standardInput: null, cancellationToken) is not { } json)
        {
            return null;
        }

        try
        {
            using var status = System.Text.Json.JsonDocument.Parse(json);
            return RexControlJson.UnixSocket(status.RootElement);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The facts of a block, or null when Rex does not know it or its answer names no session.
    /// First tries `rex block inspect &lt;block&gt; --json`; when Sindri runs headless outside any Rex session that exits non-zero,
    /// so we fall back to `rex block ls -A --short=false` to resolve the owning session and re-inspect with `-s &lt;session&gt;`.
    /// </summary>
    /// <param name="rex">The binary.</param>
    /// <param name="block">The block id, already checked with <see cref="Core.Sessions.RexBlockId"/>.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The facts, or null.</returns>
    internal RexBlockFacts? Inspect(RexBinary rex, string block, CancellationToken cancellationToken)
    {
        if (Call(rex, RexArgv.Inspect(block), standardInput: null, cancellationToken) is { } direct)
        {
            return RexBlockFacts.Parse(direct);
        }

        if (FindSessionForBlock(rex, block, cancellationToken) is not { } session)
        {
            return null;
        }

        return Call(rex, RexArgv.InspectInSession(session, block), standardInput: null, cancellationToken) is { } scoped
            ? RexBlockFacts.Parse(scoped)
            : null;
    }

    /// <summary>The block ids in one window (`rex block ls -s S -w W --json`), or null when Rex failed or its answer has no `blocks` array.</summary>
    /// <param name="rex">The binary.</param>
    /// <param name="session">The window's session id, already checked with <see cref="Core.Sessions.RexBlockId"/>.</param>
    /// <param name="window">The window id, already checked the same way.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The ids, or null.</returns>
    internal IReadOnlyList<string>? WindowBlockIds(RexBinary rex, string session, string window, CancellationToken cancellationToken)
    {
        if (Call(rex, RexArgv.ListWindowBlocks(session, window), standardInput: null, cancellationToken) is not { } json)
        {
            return null;
        }

        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object
                || !document.RootElement.TryGetProperty("blocks", out var blocks)
                || blocks.ValueKind != System.Text.Json.JsonValueKind.Array)
            {
                return null;
            }

            return [.. blocks.EnumerateArray()
                .Select(static b => b.ValueKind == System.Text.Json.JsonValueKind.Object && b.TryGetProperty("block_id", out var id) && id.ValueKind == System.Text.Json.JsonValueKind.String ? id.GetString() : null)
                .OfType<string>()];
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    // Parses the tabular output of `rex block ls -A --short=false`:
    // SESSION  WINDOW  ID  FLAVOR  LABEL  PLACEMENT  OWNER
    private string? FindSessionForBlock(RexBinary rex, string block, CancellationToken cancellationToken)
    {
        if (Call(rex, RexArgv.ListAllBlocks(), standardInput: null, cancellationToken) is not { } listing)
        {
            return null;
        }

        foreach (var rawLine in listing.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith("SESSION", StringComparison.Ordinal))
            {
                continue;
            }

            var columns = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (columns.Length >= 3 && string.Equals(columns[2], block, StringComparison.Ordinal) && Core.Sessions.RexBlockId.IsValid(columns[0]))
            {
                return columns[0];
            }
        }

        return null;
    }
}
