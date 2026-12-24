using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// Hosts the Centralized Mate natively as a Rex terminal session when Rex is installed and answering. Returns null when Rex is
/// unavailable so MateStarter falls back to tmux. Every Sindri of the user talks to the same Rex, so the session's label carries
/// the home (issue 5954): <see cref="MateSession.RexLabel"/> for the default home, that plus a hash of the path for any other.
/// A session with another label is never found, typed into or stopped.
/// </summary>
internal sealed class RexMateHost(IToolRunner runner, Func<string, string?> environment, IReadOnlyList<string>? systemFolders = null, string? label = null) : IMateRexHost
{
    private static readonly string[] _common = ["--autostart=false", "--timeout", "5s"];
    private readonly RexCli _cli = new(runner, environment, systemFolders);
    private readonly string _label = label ?? MateSession.RexLabel;

    /// <inheritdoc/>
    public async ValueTask<MateRexBlock?> Find(CancellationToken cancellationToken)
    {
        if (_cli.Locate() is not { } rex)
        {
            return null;
        }

        return await Task.Run(() => FindSync(rex, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask<bool?> Presence(CancellationToken cancellationToken)
    {
        if (_cli.Locate() is not { } rex)
        {
            return false;
        }

        return await Task.Run(() => PresenceSync(rex, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask<Result<MateRexBlock?>> Start(
        string workDir,
        IReadOnlyList<string> argv,
        IReadOnlyDictionary<string, string> env,
        CancellationToken cancellationToken)
    {
        if (_cli.Locate() is not { } rex)
        {
            return Results.Success<MateRexBlock?>(value: null);
        }

        return await Task.Run(() => StartSync(rex, workDir, argv, env, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask Stop(CancellationToken cancellationToken)
    {
        if (_cli.Locate() is not { } rex)
        {
            return;
        }

        await Task.Run(() => StopSync(rex, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    // A hung server ends as TimedOut: the runner's clock starts before rex's own --timeout. A rex that exits with an error has no server to hold a Mate.
    private bool? PresenceSync(RexBinary rex, CancellationToken cancellationToken)
    {
        var run = _cli.Ask(rex, [.. _common, "ls", "--json"], cancellationToken);
        return run.Outcome switch
        {
            ToolOutcome.Exited => run.ExitCode == 0 && ParseSessionIds(run.Output, _label).Count > 0,
            ToolOutcome.Missing => false,
            ToolOutcome.TimedOut or ToolOutcome.Cancelled => null,
            _ => throw new InvalidOperationException("unknown tool outcome"),
        };
    }

    private MateRexBlock? FindSync(RexBinary rex, CancellationToken cancellationToken)
    {
        if (!_cli.Answers(rex, cancellationToken) || FindSessionId(rex, cancellationToken) is not { } sessionId)
        {
            return null;
        }

        var blocksJson = _cli.Call(rex, [.. _common, "block", "ls", "-s", sessionId, "--json"], standardInput: null, cancellationToken);
        return blocksJson is null ? null : ParsePlacedBlock(sessionId, blocksJson);
    }

    private Result<MateRexBlock?> StartSync(
        RexBinary rex,
        string workDir,
        IReadOnlyList<string> argv,
        IReadOnlyDictionary<string, string> env,
        CancellationToken cancellationToken)
    {
        if (!_cli.Answers(rex, cancellationToken))
        {
            return Results.Success<MateRexBlock?>(value: null);
        }

        StopSync(rex, cancellationToken);
        var created = _cli.Call(rex, BuildNewArgv(_label, workDir, argv, env), standardInput: null, cancellationToken);
        if (created is null || ParseCreated(created) is not { } block)
        {
            return SindriErrors.MateStartFailed.With("rex could not start the Mate session");
        }

        return Results.Success<MateRexBlock?>(block);
    }

    private void StopSync(RexBinary rex, CancellationToken cancellationToken)
    {
        if (!_cli.Answers(rex, cancellationToken))
        {
            return;
        }

        foreach (var sid in FindAllSessionIds(rex, cancellationToken))
        {
            _ = _cli.Call(rex, [.. _common, "kill", sid], standardInput: null, cancellationToken);
        }
    }

    private string? FindSessionId(RexBinary rex, CancellationToken cancellationToken) =>
        FindAllSessionIds(rex, cancellationToken).FirstOrDefault();

    private List<string> FindAllSessionIds(RexBinary rex, CancellationToken cancellationToken)
    {
        var json = _cli.Call(rex, [.. _common, "ls", "--json"], standardInput: null, cancellationToken);
        return string.IsNullOrWhiteSpace(json) ? [] : ParseSessionIds(json, _label);
    }

    private static List<string> ParseSessionIds(string json, string label)
    {
        var ids = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!TryArray(doc.RootElement, "sessions", out var sessions))
            {
                return ids;
            }

            foreach (var item in sessions.EnumerateArray())
            {
                if (string.Equals(Str(item, "label"), label, StringComparison.Ordinal) && ValidId(Str(item, "session_id")) is { } sid)
                {
                    ids.Add(sid);
                }
            }
        }
        catch (JsonException)
        {
            // ignore malformed rex ls output
        }

        return ids;
    }

    private static string[] BuildNewArgv(string label, string workDir, IReadOnlyList<string> argv, IReadOnlyDictionary<string, string> env)
    {
        var args = new List<string>(_common.Length + 8 + (env.Count * 2) + argv.Count);
        args.AddRange(_common);
        args.Add("new");
        args.Add(label);
        args.Add("--json");
        args.Add("--cwd");
        args.Add(workDir);
        foreach (var (key, value) in env)
        {
            args.Add("--env");
            args.Add(key + "=" + value);
        }

        args.Add("--");
        args.AddRange(argv);
        return [.. args];
    }

    private static MateRexBlock? ParseCreated(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (ValidId(Str(root, "session_id")) is not { } sid || !TryArray(root, "initial_windows", out var windows) || windows.GetArrayLength() == 0)
            {
                return null;
            }

            if (!TryArray(windows[0], "block_ids", out var blocks) || blocks.GetArrayLength() == 0)
            {
                return null;
            }

            var bid = blocks[0].ValueKind == JsonValueKind.String ? ValidId(blocks[0].GetString()) : null;
            return bid is not null ? new MateRexBlock(sid, bid) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static MateRexBlock? ParsePlacedBlock(string sessionId, string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!TryArray(doc.RootElement, "blocks", out var blocks))
            {
                return null;
            }

            foreach (var item in blocks.EnumerateArray())
            {
                if (string.Equals(Str(item, "placement"), "placed", StringComparison.Ordinal) && ValidId(Str(item, "block_id")) is { } bid)
                {
                    return new MateRexBlock(sessionId, bid);
                }
            }
        }
        catch (JsonException)
        {
            // ignore malformed rex block ls output
        }

        return null;
    }

    private static bool TryArray(JsonElement obj, string name, out JsonElement array) =>
        obj.TryGetProperty(name, out array) && array.ValueKind == JsonValueKind.Array;

    private static string? Str(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var val) && val.ValueKind == JsonValueKind.String ? val.GetString() : null;

    private static string? ValidId(string? value) =>
        value is { Length: > 0 } && RexBlockId.IsValid(value) ? value : null;
}
