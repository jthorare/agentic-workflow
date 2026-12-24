using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The terminal of a launch in Sindri's tmux server. A stub until the next commit.</summary>
/// <param name="host">The tmux host.</param>
internal sealed class TmuxLaunchTerminal(TmuxSessionHost host) : ILaunchTerminal
{
    public ValueTask<string?> Tail(LaunchId launch, CancellationToken cancellationToken)
    {
        _ = host;   // red stub
        return ValueTask.FromResult<string?>(null);
    }
}
