using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.TerminalDelivery;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Card replies into a launch's tmux session.</summary>
/// <param name="tmux">The tmux host the launches run on.</param>
/// <param name="home">Sindri's home, where a wrap writes down that its agent has ended (<see cref="LaunchEndFile"/>).</param>
/// <param name="files">The launch notes, which say whether the agent's turn is over.</param>
internal sealed class TmuxCardReplyTerminal(TmuxSessionHost tmux, string home, ILaunchFiles files) : ICardReplyTerminal
{
    public ValueTask<TerminalInput> Input(LaunchId launch, CancellationToken cancellationToken) =>
        Ended(launch) ? ValueTask.FromResult(TerminalInput.Ended) : tmux.Input(Host(launch), cancellationToken);

    public ValueTask<CardReplySend> Send(LaunchId launch, string line, CancellationToken cancellationToken) =>
        Ended(launch) ? ValueTask.FromResult(CardReplySend.Refused) : tmux.SendReply(Host(launch), line, cancellationToken, idle: () => files.TurnOver(launch));

    public async ValueTask<bool> HasEmptyBox(LaunchId launch, CancellationToken cancellationToken) =>
        !Ended(launch) && await tmux.ShowsEmptyBox(Host(launch), cancellationToken).ConfigureAwait(false);

    public async ValueTask<bool> HasIdlePrompt(LaunchId launch, AgentId provider, CancellationToken cancellationToken) =>
        !Ended(launch) && await tmux.ShowsIdlePrompt(Host(launch), provider.Value, cancellationToken).ConfigureAwait(false);

    public async ValueTask<bool> HasDrawn(LaunchId launch, CancellationToken cancellationToken) =>
        !Ended(launch) && await tmux.ShowsBoxOrQuestion(Host(launch), cancellationToken).ConfigureAwait(false);

    public async ValueTask<bool> Holds(LaunchId launch, string line, CancellationToken cancellationToken) =>
        !Ended(launch) && await tmux.BoxHolds(Host(launch), line, cancellationToken).ConfigureAwait(false);

    // why (issue 6675): an agent that ended while Sindri was away leaves its wrap, and so its pane, alive until the exit is reported. The pane would take the text and nobody would read it.
    private bool Ended(LaunchId launch) => File.Exists(LaunchEndFile.PathFor(home, launch));

    private static HostRef Host(LaunchId launch) => new(HostKind.Tmux, LaunchSessionName.For(launch));
}
