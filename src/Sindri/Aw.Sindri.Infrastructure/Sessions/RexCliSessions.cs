using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// <see cref="IRexSessions"/> over the `rex` CLI (boards spec D6, review R3-07). The block id is checked with <see cref="RexBlockId"/> again here, so it can't start with '-' and is never a flag. `rex` is found on a safe PATH
/// (absolute entries only, then the system folders), never on a relative or empty entry or the repo's, and run by its full path with the same PATH. Three calls, each with --autostart=false (Sindri never starts a Rex server) and --timeout 3s:
/// `rex version` (the probe: 1.0.2 has no --version), `rex block inspect &lt;block&gt; --json` (its top-level 'session_id'), then `rex focus -s &lt;session&gt; -b &lt;block&gt;`. Any other ending is SND-BOARD-005.
/// </summary>
/// <param name="runner">Runs `rex`.</param>
/// <param name="environment">Reads an environment variable (PATH).</param>
/// <param name="systemFolders">The folders after the inherited PATH; null: <see cref="SystemFolders"/> (a test passes none).</param>
internal sealed class RexCliSessions(IToolRunner runner, Func<string, string?> environment, IReadOnlyList<string>? systemFolders = null) : IRexSessions
{
    internal static readonly string[] SystemFolders = ["/usr/local/bin", "/opt/homebrew/bin", "/usr/bin", "/bin"];
    private static readonly TimeSpan _callTimeout = TimeSpan.FromSeconds(5);
    private static readonly string[] _common = ["--autostart=false", "--timeout", "3s"];

    public ValueTask<Result<string>> Focus(string block, CancellationToken cancellationToken)
    {
        if (!RexBlockId.IsValid(block))
        {
            return ValueTask.FromResult<Result<string>>(Unavailable("the block id is not a Rex id"));
        }

        var path = SafePath(environment("PATH"), systemFolders);
        var rex = Find(path);
        return ValueTask.FromResult(rex is null ? Unavailable("rex is not installed (fix: install the Rex app and its CLI)") : Run(rex, path, block, cancellationToken));
    }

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

    private static string? Find(IReadOnlyList<string> path) => path.Select(static folder => Path.Combine(folder, "rex")).FirstOrDefault(static candidate => File.Exists(candidate));

    private static Error Unavailable(string why) => SindriErrors.RexUnavailable.With($"{why} (fix: open the Rex app, or use the card's >_ Peek terminal)");

    private Result<string> Run(string rex, IReadOnlyList<string> path, string block, CancellationToken cancellationToken)
    {
        var options = new ToolRunOptions(Environment: new Dictionary<string, string?>(StringComparer.Ordinal) { ["PATH"] = string.Join(Path.PathSeparator, path) });
        if (Call(rex, [.. _common, "version"], options, cancellationToken) is not { } probe || probe.Trim().Length == 0)
        {
            return Unavailable("the Rex server did not answer `rex version`");
        }

        if (Call(rex, [.. _common, "block", "inspect", block, "--json"], options, cancellationToken) is not { } inspected || SessionOf(inspected) is not { } session)
        {
            return Unavailable("Rex gave no session for that block");
        }

        return Call(rex, [.. _common, "focus", "-s", session, "-b", block], options, cancellationToken) is null
            ? Unavailable("Rex could not focus that block")
            : session;
    }

    /// <summary>Standard output when `rex` ran and exited 0, else null.</summary>
    private string? Call(string rex, string[] arguments, ToolRunOptions options, CancellationToken cancellationToken)
    {
        var run = runner.Run(rex, arguments, _callTimeout, options, cancellationToken);
        return run is { Outcome: ToolOutcome.Exited, ExitCode: 0 } ? run.Output : null;
    }

    /// <summary>The top-level 'session_id' of the `rex block inspect --json` answer, when it passes <see cref="RexBlockId"/>; a nested one never counts.</summary>
    private static string? SessionOf(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("session_id", out var id) && id.ValueKind == JsonValueKind.String && RexBlockId.IsValid(id.GetString())
                ? id.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
