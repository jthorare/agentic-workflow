using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// <see cref="IRexSessions"/> over the `rex` CLI (boards spec D6, review R3-07). The block id is checked with <see cref="RexBlockId"/> again here, so it can't start with '-' and is never a flag. `rex` is found and run by
/// <see cref="RexCli"/> (a safe PATH, the full path). The calls (<see cref="RexArgv"/>), each with --autostart=false (no call starts a Rex server; opening the Rex app may) and --timeout 3s:
/// `rex ls --json`, `rex block inspect &lt;block&gt; --json` (its top-level 'session_id'), then `rex focus -s &lt;session&gt; -b &lt;block&gt;`. Any other ending is SND-BOARD-005.
/// </summary>
/// <param name="runner">Runs `rex`.</param>
/// <param name="environment">Reads an environment variable (PATH).</param>
/// <param name="systemFolders">The folders after the inherited PATH; null: <see cref="RexCli.SystemFolders"/> (a test passes none).</param>
/// <param name="activateApp">Optional hook to bring the Rex desktop app to the foreground (defaults to `open -a Rex` on macOS).</param>
/// <param name="clock">Times the wait for an opened block; null: the system clock.</param>
/// <param name="pause">Waits between two questions to `rex`; null: a real wait (a test passes its own).</param>
internal sealed partial class RexCliSessions(IToolRunner runner, Func<string, string?> environment, IReadOnlyList<string>? systemFolders = null, Action? activateApp = null, TimeProvider? clock = null, Action<TimeSpan>? pause = null) : IRexSessions
{
    private readonly RexCli _cli = new(runner, environment, systemFolders);

    public ValueTask<Result<string>> Focus(string block, CancellationToken cancellationToken)
    {
        if (!RexBlockId.IsValid(block))
        {
            return ValueTask.FromResult<Result<string>>(Unavailable("the block id is not a Rex id"));
        }

        var rex = _cli.Locate();
        return ValueTask.FromResult(rex is null ? Unavailable("rex is not installed", "install the Rex app and its CLI") : Run(rex, block, cancellationToken));
    }

    public ValueTask<Result<RexOpenedBlock>> OpenTmux(string label, string socket, bool socketIsPath, string tmuxSession, CancellationToken cancellationToken)
    {
        if (!RexBlockId.IsValid(label) || !RexBlockId.IsValid(tmuxSession) || !ValidSocket(socket, socketIsPath))
        {
            return ValueTask.FromResult<Result<RexOpenedBlock>>(Unavailable("the tmux attach target is not valid"));
        }

        var rex = _cli.Locate();
        return ValueTask.FromResult(rex is null
            ? Unavailable("rex is not installed", "install the Rex app and its CLI")
            : RunOpenTmux(rex, new TmuxOpenTarget(label, socket, socketIsPath, tmuxSession), cancellationToken));
    }

    /// <summary>The PATH `rex` is looked up on and run with (<see cref="RexCli.SafePath"/>).</summary>
    /// <param name="inherited">This process's PATH, or null.</param>
    /// <param name="system">The folders that follow it; null: <see cref="RexCli.SystemFolders"/>.</param>
    /// <returns>The folders, in order.</returns>
    internal static IReadOnlyList<string> SafePath(string? inherited, IReadOnlyList<string>? system = null) => RexCli.SafePath(inherited, system);

    private const string OpenTheApp = "open the Rex app, or use the card's >_ Peek terminal";

    // One fix per message: the caller names its own when opening the app would not help.
    private static Error Unavailable(string why, string fix = OpenTheApp) => SindriErrors.RexUnavailable.With($"{why} (fix: {fix})");

    private Result<string> Run(RexBinary rex, string block, CancellationToken cancellationToken)
    {
        var pressed = _clock.GetTimestamp();
        if (ListSessions(rex, pressed, cancellationToken) is null)
        {
            return Unavailable("the Rex server did not answer `rex ls --json`");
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
        var shown = Show(rex, facts.Session, facts.Window, pressed, cancellationToken);
        return shown.IsError ? shown.Error : facts.Session;
    }

    private sealed record TmuxOpenTarget(string Label, string Socket, bool SocketIsPath, string TmuxSession);

    private Result<RexOpenedBlock> RunOpenTmux(RexBinary rex, TmuxOpenTarget target, CancellationToken cancellationToken)
    {
        var pressed = _clock.GetTimestamp();
        if (ListSessions(rex, pressed, cancellationToken) is not { } sessions)
        {
            return Unavailable("the Rex server did not answer `rex ls --json`");
        }

        if (FindExistingPlaced(rex, sessions, target.Label, cancellationToken) is { } existing)
        {
            if (_cli.Call(rex, RexArgv.Focus(existing.Session, existing.Block), standardInput: null, cancellationToken) is null)
            {
                return Unavailable("Rex could not focus that session");
            }

            var reshown = Show(rex, existing.Session, existing.Window, pressed, cancellationToken);
            return reshown.IsError ? reshown.Error : new RexOpenedBlock(existing.Block, existing.Session);
        }

        var attach = target.SocketIsPath ? TmuxAttachLine.Argv(target.Socket, target.TmuxSession) : TmuxAttachLine.NamedArgv(target.Socket, target.TmuxSession);
        var created = _cli.Call(rex, RexArgv.NewSession(target.Label, attach), standardInput: null, cancellationToken);
        if (ParseCreated(created) is not { } opened)
        {
            return Unavailable("Rex could not open a terminal attached to that tmux session");
        }

        _ = _cli.Call(rex, RexArgv.Focus(opened.Session, opened.Block), standardInput: null, cancellationToken);
        var shown = Show(rex, opened.Session, opened.Window, pressed, cancellationToken);
        return shown.IsError ? shown.Error : new RexOpenedBlock(opened.Block, opened.Session);
    }

    private (string Session, string Block, string? Window)? FindExistingPlaced(RexBinary rex, string sessions, string label, CancellationToken cancellationToken)
    {
        if (FindSessionId(sessions, label) is not { } sid)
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

    private static string? FindSessionId(string json, string label)
    {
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

    private static bool ValidSocket(string socket, bool socketIsPath) =>
        socket is { Length: > 0 } && (socketIsPath ? socket.StartsWith('/') && !socket.Split('/').Contains("..", StringComparer.Ordinal) : RexBlockId.IsValid(socket));
}
