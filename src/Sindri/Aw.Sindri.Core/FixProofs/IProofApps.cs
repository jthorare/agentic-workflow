using Aw.Kernel;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>
/// Port: starts a repo's app from a commit (the runner of issue 7047). The adapter makes the checkout, holds the rule that a person approved the commands, and stops
/// everything it started when the run is disposed.
/// </summary>
public interface IProofApps
{
    /// <summary>Starts the app and waits until it answers.</summary>
    /// <param name="repoPath">The repo's main checkout.</param>
    /// <param name="commit">The commit to start from.</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>The running app; SND-PROOF-004 when this commit's app did not come up, which makes the proof say "can't tell"; any other error means it may not or can't be tried, and ends the job with it.</returns>
    public ValueTask<Result<IProofApp>> Start(string repoPath, string commit, CancellationToken cancellationToken);
}
