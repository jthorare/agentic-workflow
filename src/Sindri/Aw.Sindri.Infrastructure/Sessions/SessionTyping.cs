using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using HostKind = Aw.Sindri.Core.Launch.HostKind;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// Types into a session on Sindri's own tmux server the way a card reply is typed, under the same lock of its pane. It asks right before the text and before Enter
/// whether the meant process is still there. It types the careful way (<see cref="CarefulTyping"/>).
/// </summary>
/// <param name="tmux">The tmux host.</param>
/// <param name="processes">The processes that run now.</param>
internal sealed class SessionTyping(TmuxSessionHost tmux, IProcessTable processes) : ISessionTyping
{
    public async ValueTask<bool> IsThere(string tmuxSession, int pid, long startTicks, CancellationToken cancellationToken) =>
        await tmux.PanePid(Host(tmuxSession), cancellationToken).ConfigureAwait(false) is { } pane
        && PreviewRules.InPane(pid, startTicks, pane, processes.Read(cancellationToken) is { IsSuccess: true } read ? read.Value : []);

    public async ValueTask<MateSend> Send(TypingTarget target, string line, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        var careful = new CarefulTyping(target.Codex);
        var sent = await tmux.SendCarefully(Host(target.TmuxSession), line, careful, () => IsThere(target.TmuxSession, target.Pid, target.StartTicks, cancellationToken), cancellationToken).ConfigureAwait(false);
        return careful.Unreadable ? MateSend.Unreadable : MateTerminal.Of(sent);
    }

    private static HostRef Host(string tmuxSession) => new(HostKind.Tmux, tmuxSession);
}
