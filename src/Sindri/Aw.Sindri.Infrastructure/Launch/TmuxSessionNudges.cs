using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Types the idle sweep's one re-prompt into a Step session's tmux pane. A session another host runs (T3) is not typed into: the sweep then counts it nudged and ends it if it stays idle.</summary>
/// <param name="tmux">The tmux host the Step sessions run on.</param>
/// <param name="files">The launch notes, which say whether the agent has reported its start.</param>
internal sealed class TmuxSessionNudges(TmuxSessionHost tmux, ILaunchFiles files) : ISessionNudges
{
    /// <inheritdoc/>
    // why: Sindri types only to an agent that has reported its start; text typed earlier can get lost
    public ValueTask<bool> Send(LaunchId launch, string text, CancellationToken cancellationToken) =>
        files.Started(launch) ? tmux.SendLine(Host(launch), text, cancellationToken, () => files.TurnOver(launch)) : ValueTask.FromResult(false);

    /// <inheritdoc/>
    public bool Busy(LaunchId launch) => tmux.Typing(Host(launch));

    private static HostRef Host(LaunchId launch) => new(HostKind.Tmux, LaunchSessionName.For(launch));
}
