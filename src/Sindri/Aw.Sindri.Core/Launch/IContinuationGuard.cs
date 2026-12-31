using Aw.Sindri.Core.Ids;
namespace Aw.Sindri.Core.Launch;

/// <summary>Whether an ended graph step may be continued in its own worktree without a second agent.</summary>
public interface IContinuationGuard
{
    /// <summary>Checks that the launch's session is gone and that no process works in the step's worktree.</summary>
    /// <param name="launch">The ended launch.</param>
    /// <param name="origin">The node run whose worktree and branch the continuation takes.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Null when it may be continued; else why not, also when the host can't say.</returns>
    public ValueTask<string?> Refusal(LaunchId launch, NodeRunAddress origin, CancellationToken cancellationToken);
}
