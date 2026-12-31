using Aw.Kernel;

using Aw.Kernel.Registration;

namespace Aw.Sindri.Features.Boards;

/// <summary>Groups the scheduled watches run on every 'board-pr-sweep' tick.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed record BoardPrSweepWatches(
    BoardRevertWatch Reverts,
    BoardWorktreeWatch Worktrees,
    BoardHandsOffSweep HandsOff,
    BoardClosedIssueSweep? ClosedIssues = null,
    BoardDoneRunsSweep? DoneRuns = null,
    EndedRunTrees? EndedTrees = null,
    CardBranchPulls? Pulls = null)
{
    /// <summary>Gives cards the pull requests of their branches, clears finished cards and the failed runs they left behind; each part runs whatever the other met, and the first error is returned.</summary>
    /// <returns>How many cards moved to Done or were archived, how many failed runs were marked seen, how many worktrees were removed and how many cards got their pull request.</returns>
    public async ValueTask<Result<(int Cards, int Runs, int Trees, int Pulls)>> Clean(CancellationToken cancellationToken)
    {
        var read = new Dictionary<string, Result<RepoHeads?>>(StringComparer.OrdinalIgnoreCase);
        var pulls = Pulls is null ? Results.Success(0) : await Pulls.Run(read, cancellationToken).ConfigureAwait(false);
        var cards = ClosedIssues is null ? Results.Success(0) : await ClosedIssues.Run(read, cancellationToken).ConfigureAwait(false);
        var runs = DoneRuns is null ? Results.Success(0) : await DoneRuns.Run(cancellationToken).ConfigureAwait(false);
        var trees = EndedTrees is null ? Results.Success(0) : await EndedTrees.Run(cancellationToken).ConfigureAwait(false);
        return cards.IsError ? cards.Error
            : runs.IsError ? runs.Error
            : trees.IsError ? trees.Error
            : pulls.IsError ? pulls.Error
            : (cards.Value, runs.Value, trees.Value, pulls.Value);
    }
}
