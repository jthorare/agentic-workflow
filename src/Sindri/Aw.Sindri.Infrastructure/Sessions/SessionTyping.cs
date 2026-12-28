using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using HostKind = Aw.Sindri.Core.Launch.HostKind;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// Types into a session on Sindri's own tmux server the way a card reply is typed, under the same lock of its pane. It asks right before the text and before Enter
/// whether the meant process is still there. It types nothing when the screen shows that Enter would pick an option, and reads it again right before Enter.
/// </summary>
/// <param name="tmux">The tmux host.</param>
/// <param name="processes">The processes that run now.</param>
internal sealed class SessionTyping(TmuxSessionHost tmux, IProcessTable processes) : ISessionTyping
{
    public async ValueTask<bool> IsThere(string tmuxSession, int pid, long startTicks, CancellationToken cancellationToken) =>
        await tmux.PanePid(Host(tmuxSession), cancellationToken).ConfigureAwait(false) is { } pane
        && PreviewRules.InPane(pid, startTicks, pane, processes.Read(cancellationToken) is { IsSuccess: true } read ? read.Value : []);

    // why: an ordinary session asks for permissions often, so its chat types only into a screen it can read, and Enter only into a box that still shows the text
    public async ValueTask<MateSend> Send(string tmuxSession, int pid, long startTicks, string line, CancellationToken cancellationToken)
    {
        var careful = new CarefulTyping();
        var sent = await Type(new TypingTarget(tmuxSession, pid, startTicks), line, careful, cancellationToken).ConfigureAwait(false);
        return careful.Unreadable ? MateSend.Unreadable : sent;
    }

    /// <summary>Types like <see cref="Send"/>; without <paramref name="careful"/> an unreadable screen or an emptied box stops nothing (the Mate).</summary>
    internal async ValueTask<MateSend> Type(TypingTarget target, string line, CarefulTyping? careful, CancellationToken cancellationToken) =>
        await tmux.SendReply(Host(target.TmuxSession), line, cancellationToken, () => IsThere(target.TmuxSession, target.Pid, target.StartTicks, cancellationToken), careful).ConfigureAwait(false) switch
        {
            CardReplySend.Refused => MateSend.Refused,
            CardReplySend.Asking => MateSend.Asking,
            CardReplySend.Sent => MateSend.Delivered,
            CardReplySend.Unchecked => MateSend.Sent,
            CardReplySend.Unknown => MateSend.Uncertain,
            _ => MateSend.Uncertain,
        };

    private static HostRef Host(string tmuxSession) => new(HostKind.Tmux, tmuxSession);
}
