using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Types the idle sweep's one re-prompt into a Step session's tmux pane. A session another host runs (T3) is not typed into: the sweep then counts it nudged and ends it if it stays idle.</summary>
/// <param name="tmux">The tmux host the Step sessions run on.</param>
internal sealed class TmuxSessionNudges(TmuxSessionHost tmux) : ISessionNudges
{
    /// <inheritdoc/>
    public ValueTask<bool> Send(LaunchId launch, string text, CancellationToken cancellationToken) =>
        tmux.SendLine(Host(launch), text, cancellationToken);

    /// <inheritdoc/>
    public bool Busy(LaunchId launch) => tmux.Typing(Host(launch));

    private static HostRef Host(LaunchId launch) => new(HostKind.Tmux, LaunchSessionName.For(launch));
}
