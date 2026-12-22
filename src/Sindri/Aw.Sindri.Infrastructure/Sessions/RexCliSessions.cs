using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// <see cref="IRexSessions"/> over the `rex` CLI (boards spec D6, review R3-07). The block id is checked with <see cref="RexBlockId"/> again here, so it can't start with '-' and is never a flag. `rex` is found and run by
/// <see cref="RexCli"/> (a safe PATH, the full path). Three calls (<see cref="RexArgv"/>), each with --autostart=false (Sindri never starts a Rex server) and --timeout 3s:
/// `rex version` (the probe: 1.0.2 has no --version), `rex block inspect &lt;block&gt; --json` (its top-level 'session_id'), then `rex focus -s &lt;session&gt; -b &lt;block&gt;`. Any other ending is SND-BOARD-005.
/// </summary>
/// <param name="runner">Runs `rex`.</param>
/// <param name="environment">Reads an environment variable (PATH).</param>
/// <param name="systemFolders">The folders after the inherited PATH; null: <see cref="RexCli.SystemFolders"/> (a test passes none).</param>
/// <param name="activateApp">Optional hook to bring the Rex desktop app to the foreground (defaults to `open -a Rex` on macOS).</param>
internal sealed class RexCliSessions(IToolRunner runner, Func<string, string?> environment, IReadOnlyList<string>? systemFolders = null, Action? activateApp = null) : IRexSessions
{
    private readonly RexCli _cli = new(runner, environment, systemFolders);

    public ValueTask<Result<string>> Focus(string block, CancellationToken cancellationToken)
    {
        if (!RexBlockId.IsValid(block))
        {
            return ValueTask.FromResult<Result<string>>(Unavailable("the block id is not a Rex id"));
        }

        var rex = _cli.Locate();
        return ValueTask.FromResult(rex is null ? Unavailable("rex is not installed (fix: install the Rex app and its CLI)") : Run(rex, block, cancellationToken));
    }

    public ValueTask<Result<RexOpenedBlock>> OpenTmux(string label, string socket, bool socketIsPath, string tmuxSession, CancellationToken cancellationToken)
    {
        if (!RexBlockId.IsValid(label) || !RexBlockId.IsValid(tmuxSession) || !ValidSocket(socket, socketIsPath))
        {
            return ValueTask.FromResult<Result<RexOpenedBlock>>(Unavailable("the tmux attach target is not valid"));
        }

        var rex = _cli.Locate();
        return ValueTask.FromResult(rex is null
            ? Unavailable("rex is not installed (fix: install the Rex app and its CLI)")
            : RunOpenTmux(rex, new TmuxOpenTarget(label, socket, socketIsPath, tmuxSession), cancellationToken));
    }

    /// <summary>The PATH `rex` is looked up on and run with (<see cref="RexCli.SafePath"/>).</summary>
    /// <param name="inherited">This process's PATH, or null.</param>
    /// <param name="system">The folders that follow it; null: <see cref="RexCli.SystemFolders"/>.</param>
    /// <returns>The folders, in order.</returns>
    internal static IReadOnlyList<string> SafePath(string? inherited, IReadOnlyList<string>? system = null) => RexCli.SafePath(inherited, system);

    private static Error Unavailable(string why) => SindriErrors.RexUnavailable.With($"{why} (fix: open the Rex app, or use the card's >_ Peek terminal)");

    private Result<string> Run(RexBinary rex, string block, CancellationToken cancellationToken)
    {
        if (!_cli.Answers(rex, cancellationToken))
        {
            return Unavailable("the Rex server did not answer `rex version`");
        }

        if (_cli.Inspect(rex, block, cancellationToken) is not { } facts)
        {
            return Unavailable("Rex gave no session for that block");
        }

        if (_cli.Call(rex, RexArgv.Focus(facts.Session, block), standardInput: null, cancellationToken) is null)
        {
            return Unavailable("Rex could not focus that block");
        }

        // Best-effort: switch the Rex desktop client to the block's session/window and raise Rex so Open in Rex jumps there immediately.
        if (facts.Owner is { Length: > 0 } owner)
        {
            _ = _cli.Call(rex, RexArgv.SelectSession(owner, facts.Session, facts.Window), standardInput: null, cancellationToken);
            RaiseApp(cancellationToken);
        }

        return facts.Session;
    }

    private sealed record TmuxOpenTarget(string Label, string Socket, bool SocketIsPath, string TmuxSession);

    private Result<RexOpenedBlock> RunOpenTmux(RexBinary rex, TmuxOpenTarget target, CancellationToken cancellationToken)
    {
        if (!_cli.Answers(rex, cancellationToken))
        {
            return Unavailable("the Rex server did not answer `rex version`");
        }

        if (FindExistingPlaced(rex, target.Label, cancellationToken) is { } existing)
        {
            if (_cli.Call(rex, RexArgv.Focus(existing.Session, existing.Block), standardInput: null, cancellationToken) is null)
            {
                return Unavailable("Rex could not focus that session");
            }

            SelectOnAppClient(rex, existing.Session, existing.Window, cancellationToken);
            return new RexOpenedBlock(existing.Block, existing.Session);
        }

        var attach = target.SocketIsPath ? TmuxAttachLine.Argv(target.Socket, target.TmuxSession) : TmuxAttachLine.NamedArgv(target.Socket, target.TmuxSession);
        var created = _cli.Call(rex, RexArgv.NewSession(target.Label, attach), standardInput: null, cancellationToken);
        if (ParseCreated(created) is not { } opened)
        {
            return Unavailable("Rex could not open a terminal attached to that tmux session");
        }

        _ = _cli.Call(rex, RexArgv.Focus(opened.Session, opened.Block), standardInput: null, cancellationToken);
        SelectOnAppClient(rex, opened.Session, opened.Window, cancellationToken);
        return new RexOpenedBlock(opened.Block, opened.Session);
    }

    private (string Session, string Block, string? Window)? FindExistingPlaced(RexBinary rex, string label, CancellationToken cancellationToken)
    {
        if (FindSessionId(rex, label, cancellationToken) is not { } sid)
        {
            return null;
        }

        var blocksJson = _cli.Call(rex, RexArgv.ListSessionBlocks(sid), standardInput: null, cancellationToken);
        if (ParsePlacedBlock(sid, blocksJson) is { } placed)
        {
            return placed;
        }

        _ = _cli.Call(rex, RexArgv.KillSession(sid), standardInput: null, cancellationToken);
        return null;
    }

    private string? FindSessionId(RexBinary rex, string label, CancellationToken cancellationToken)
    {
        if (_cli.Call(rex, RexArgv.ListSessions(), standardInput: null, cancellationToken) is not { } json)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!TryArray(doc.RootElement, "sessions", out var sessions))
            {
                return null;
            }

            foreach (var item in sessions.EnumerateArray())
            {
                if (string.Equals(Str(item, "label"), label, StringComparison.Ordinal) && ValidId(Str(item, "session_id")) is { } sid)
                {
                    return sid;
                }
            }
        }
        catch (JsonException)
        {
            // ignore malformed rex ls output
        }

        return null;
    }

    private void SelectOnAppClient(RexBinary rex, string session, string? window, CancellationToken cancellationToken)
    {
        if (FindAppClient(rex, cancellationToken) is { } client)
        {
            _ = _cli.Call(rex, RexArgv.NewWindow(client), standardInput: null, cancellationToken);
            _ = _cli.Call(rex, RexArgv.SelectSession(client, session, window), standardInput: null, cancellationToken);
            RaiseApp(cancellationToken);
        }
    }

    private void RaiseApp(CancellationToken cancellationToken)
    {
        if (activateApp is not null)
        {
            activateApp();
            return;
        }

        if (systemFolders is null && OperatingSystem.IsMacOS() && File.Exists("/usr/bin/open"))
        {
            _ = runner.Run("/usr/bin/open", ["-a", "Rex"], TimeSpan.FromSeconds(3), options: null, cancellationToken);
        }
    }

    private string? FindAppClient(RexBinary rex, CancellationToken cancellationToken)
    {
        if (_cli.Call(rex, RexArgv.ListClients(), standardInput: null, cancellationToken) is not { } json)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!TryArray(doc.RootElement, "clients", out var clients))
            {
                return null;
            }

            foreach (var item in clients.EnumerateArray())
            {
                if (!string.Equals(Str(item, "connection_state"), "connected", StringComparison.Ordinal))
                {
                    continue;
                }

                if (item.TryGetProperty("info", out var info) && info.ValueKind == JsonValueKind.Object
                    && string.Equals(Str(info, "kind"), "app", StringComparison.Ordinal)
                    && ValidId(Str(item, "client_id")) is { } cid)
                {
                    return cid;
                }
            }
        }
        catch (JsonException)
        {
            // ignore malformed rex client ls output
        }

        return null;
    }

    private static (string Session, string Block, string? Window)? ParseCreated(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (ValidId(Str(root, "session_id")) is not { } sid || !TryArray(root, "initial_windows", out var windows) || windows.GetArrayLength() == 0)
            {
                return null;
            }

            var firstWindow = windows[0];
            var wid = ValidId(Str(firstWindow, "window_id"));
            if (!TryArray(firstWindow, "block_ids", out var blocks) || blocks.GetArrayLength() == 0)
            {
                return null;
            }

            var bid = blocks[0].ValueKind == JsonValueKind.String ? ValidId(blocks[0].GetString()) : null;
            return bid is not null ? (sid, bid, wid) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static (string Session, string Block, string? Window)? ParsePlacedBlock(string sessionId, string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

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
                    return (sessionId, bid, ValidId(Str(item, "window_id")));
                }
            }
        }
        catch (JsonException)
        {
            // ignore malformed rex block ls output
        }

        return null;
    }

    private static bool ValidSocket(string socket, bool socketIsPath) =>
        socket is { Length: > 0 } && (socketIsPath ? socket.StartsWith('/') && !socket.Split('/').Contains("..", StringComparer.Ordinal) : RexBlockId.IsValid(socket));

    private static bool TryArray(JsonElement obj, string name, out JsonElement array) =>
        obj.TryGetProperty(name, out array) && array.ValueKind == JsonValueKind.Array;

    private static string? Str(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var val) && val.ValueKind == JsonValueKind.String ? val.GetString() : null;

    private static string? ValidId(string? value) =>
        value is { Length: > 0 } && RexBlockId.IsValid(value) ? value : null;
}
