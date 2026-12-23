using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Card replies into a launch's tmux session.</summary>
/// <param name="tmux">The tmux host the launches run on.</param>
internal sealed class TmuxCardReplyTerminal(TmuxSessionHost tmux) : ICardReplyTerminal
{
    public ValueTask<bool> Ready(LaunchId launch, CancellationToken cancellationToken) => tmux.AcceptsInput(Host(launch), cancellationToken);

    public ValueTask<CardReplySend> Send(LaunchId launch, string line, CancellationToken cancellationToken) => tmux.SendReply(Host(launch), line, cancellationToken);

    private static HostRef Host(LaunchId launch) => new(HostKind.Tmux, LaunchSessionName.For(launch));
}
