using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>Focuses a live session's terminal host (collector spec §6.2, CO-4a); falls back to copy.</summary>
internal sealed class SessionFocuser(IToolRunner runner, IProcessTable processes, ITerminalViewer viewer, IRexSessions rex) : ISessionFocuser
{
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(3);
    private static readonly string[] _displayVars = ["DISPLAY", "XDG_SESSION_TYPE", "DBUS_SESSION_BUS_ADDRESS"];

    public async ValueTask<SessionFocusOutcome> Focus(ObservedSession session, CancellationToken cancellationToken)
    {
        if (session.Host.RexBlock is { Length: > 0 } block && RexBlockId.IsValid(block) && (await rex.Focus(block, cancellationToken).ConfigureAwait(false)).IsSuccess)
        {
            return new SessionFocusOutcome("focused", "rex", "Brought Rex block forward");
        }
        if (await TryDetachedTmux(session, cancellationToken).ConfigureAwait(false) is { } opened)
        {
            return opened;
        }
        return session.Host.Terminal is { } terminal && FocusTerminal(terminal, cancellationToken) is { } raised
            ? raised
            : new SessionFocusOutcome("copy", "none", SessionFocusRules.CopyText(session), SessionFocusRules.CopyArgv(session));
    }

    private async ValueTask<SessionFocusOutcome?> TryDetachedTmux(ObservedSession session, CancellationToken ct)
    {
        if (!string.Equals(session.Host.Kind, "tmux", StringComparison.Ordinal) || session.Host.Tmux is not { Session: { Length: > 0 } tmuxSession, Socket: { Length: > 0 } socket, AttachedClients: null or 0 } || !SessionFocusRules.IsSafeSocket(socket))
        {
            return null;
        }
        var opened = await viewer.Open(new ViewerRequest(new HostRef(Core.Launch.HostKind.Tmux, tmuxSession), TmuxAttachLine.Argv(socket, tmuxSession), session.Title ?? tmuxSession, _budget) { Cwd = session.Cwd }, ct).ConfigureAwait(false);
        return opened.Kind is ViewerOutcomeKind.Opened or ViewerOutcomeKind.Unconfirmed ? new SessionFocusOutcome("opened-viewer", "viewer", $"Opened {opened.ViewerLabel ?? viewer.Kind} on the tmux session") : null;
    }

    private SessionFocusOutcome? FocusTerminal(Core.Sessions.TerminalFacts t, CancellationToken ct)
    {
        var from = processes.Environment(t.Pid);
        var env = _displayVars.Where(from.ContainsKey).ToDictionary(static k => k, k => (string?)from[k], StringComparer.Ordinal);
        (env["TMUX"], env["TMUX_PANE"]) = (null, null);
        var opt = new ToolRunOptions(Environment: env);
        return TryWarp(t, opt, ct) ?? TryKitty(t, opt, ct) ?? TryWezterm(t, opt, ct) ?? TryX11(t, opt, ct) ?? TryMac(t, opt, ct);
    }

    private SessionFocusOutcome? TryWarp(Core.Sessions.TerminalFacts t, ToolRunOptions opt, CancellationToken ct) => t.WarpFocusUrl is { Length: > 0 } url && SessionFocusRules.IsSafeWarpUrl(url) && Run(OperatingSystem.IsMacOS() ? "open" : "xdg-open", [url], opt, ct) ? new SessionFocusOutcome("focused", "warp", "Brought Warp forward") : null;
    private SessionFocusOutcome? TryKitty(Core.Sessions.TerminalFacts t, ToolRunOptions opt, CancellationToken ct) => t.KittyWindow is { Length: > 0 } win && t.KittyListenOn is { Length: > 0 } listen && listen.StartsWith("unix:", StringComparison.Ordinal) && Run("kitten", ["@", "--to", listen, "focus-window", "--match", "id:" + win], opt, ct) ? new SessionFocusOutcome("focused", "kitty", "Focused the kitty window") : null;
    private SessionFocusOutcome? TryWezterm(Core.Sessions.TerminalFacts t, ToolRunOptions opt, CancellationToken ct) => t.WeztermPane is { Length: > 0 } pane && Run("wezterm", ["cli", "activate-pane", "--pane-id", pane], opt, ct) ? new SessionFocusOutcome("focused", "wezterm", "Focused the WezTerm pane") : null;
    private SessionFocusOutcome? TryX11(Core.Sessions.TerminalFacts t, ToolRunOptions opt, CancellationToken ct) => !OperatingSystem.IsMacOS() && t.XWindow is { Length: > 0 } xwin && Run("wmctrl", ["-i", "-a", xwin], opt, ct) ? new SessionFocusOutcome("focused-window", "wmctrl", "Raised the terminal window: the session is in one of its tabs") : null;
    private SessionFocusOutcome? TryMac(Core.Sessions.TerminalFacts t, ToolRunOptions opt, CancellationToken ct) => OperatingSystem.IsMacOS() && MacApp(t.Name) is { } app && Run("open", ["-a", app], opt, ct) ? new SessionFocusOutcome("focused-window", "open-app", $"Raised {app}: the session is in one of its tabs") : null;
    private bool Run(string file, string[] argv, ToolRunOptions opt, CancellationToken ct) => runner.Run(file, argv, _budget, opt, ct) is { Outcome: ToolOutcome.Exited, ExitCode: 0 };
    private static string? MacApp(string name) => name.ToUpperInvariant() switch { "WARP" => "Warp", "KITTY" => "kitty", "WEZTERM" => "WezTerm", "CURSOR" => "Cursor", "CODE" => "Visual Studio Code", _ => null };
}
