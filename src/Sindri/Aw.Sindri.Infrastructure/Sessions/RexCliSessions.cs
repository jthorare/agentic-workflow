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
internal sealed partial class RexCliSessions(IToolRunner runner, Func<string, string?> environment, IReadOnlyList<string>? systemFolders = null, Action? activateApp = null) : IRexSessions
{
    private const int AppStartAttempts = 20;
    private static readonly TimeSpan _appStartPoll = TimeSpan.FromMilliseconds(250);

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

        // why: `rex focus` only moves the server's focus; the person sees nothing until an app window is told to show the session (issue 5769).
        var shown = Show(rex, new ShowTarget(facts.Owner, facts.Session, facts.Window, NewWindow: false), cancellationToken);
        return shown.IsError ? shown.Error : facts.Session;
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

            var reshown = Show(rex, new ShowTarget(Owner: null, existing.Session, existing.Window, NewWindow: true), cancellationToken);
            return reshown.IsError ? reshown.Error : new RexOpenedBlock(existing.Block, existing.Session);
        }

        var attach = target.SocketIsPath ? TmuxAttachLine.Argv(target.Socket, target.TmuxSession) : TmuxAttachLine.NamedArgv(target.Socket, target.TmuxSession);
        var created = _cli.Call(rex, RexArgv.NewSession(target.Label, attach), standardInput: null, cancellationToken);
        if (ParseCreated(created) is not { } opened)
        {
            return Unavailable("Rex could not open a terminal attached to that tmux session");
        }

        _ = _cli.Call(rex, RexArgv.Focus(opened.Session, opened.Block), standardInput: null, cancellationToken);
        var shown = Show(rex, new ShowTarget(Owner: null, opened.Session, opened.Window, NewWindow: true), cancellationToken);
        return shown.IsError ? shown.Error : new RexOpenedBlock(opened.Block, opened.Session);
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

    private sealed record ShowTarget(string? Owner, string Session, string? Window, bool NewWindow);

    // Shows the session in the Rex app and brings the app to the front. Rex runs an app action from the CLI only with Remote Control on, so a refusal is said, not swallowed.
    private Result<Unit> Show(RexBinary rex, ShowTarget target, CancellationToken cancellationToken)
    {
        if ((target.Owner ?? AwaitAppClient(rex, cancellationToken)) is not { } client)
        {
            return Unavailable("the session is in Rex, but no Rex window is connected to show it (fix: open Rex and press Open in Rex again)");
        }

        if (target.NewWindow)
        {
            _ = _cli.Call(rex, RexArgv.NewWindow(client), standardInput: null, cancellationToken);
        }

        var selected = _cli.Call(rex, RexArgv.SelectSession(client, target.Session, target.Window), standardInput: null, cancellationToken);
        _ = RaiseApp(cancellationToken);
        return selected is null
            ? Unavailable("the session is in Rex, but Rex refused to show it (fix: turn on Remote Control in Rex Settings > General)")
            : Unit.Value;
    }

    // A closed Rex.app is opened and given a few seconds to connect.
    private string? AwaitAppClient(RexBinary rex, CancellationToken cancellationToken)
    {
        if (FindAppClient(rex, cancellationToken) is { } client)
        {
            return client;
        }

        if (!RaiseApp(cancellationToken))
        {
            return null;
        }

        for (var attempt = 0; attempt < AppStartAttempts && !cancellationToken.WaitHandle.WaitOne(_appStartPoll); attempt++)
        {
            if (FindAppClient(rex, cancellationToken) is { } started)
            {
                return started;
            }
        }

        return null;
    }

    // False when this box has no way to open the app.
    private bool RaiseApp(CancellationToken cancellationToken)
    {
        if (activateApp is not null)
        {
            activateApp();
            return true;
        }

        if (systemFolders is null && OperatingSystem.IsMacOS() && File.Exists("/usr/bin/open"))
        {
            _ = runner.Run("/usr/bin/open", ["-a", "Rex"], TimeSpan.FromSeconds(3), options: null, cancellationToken);
            return true;
        }

        return false;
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

    private static bool ValidSocket(string socket, bool socketIsPath) =>
        socket is { Length: > 0 } && (socketIsPath ? socket.StartsWith('/') && !socket.Split('/').Contains("..", StringComparer.Ordinal) : RexBlockId.IsValid(socket));
}
