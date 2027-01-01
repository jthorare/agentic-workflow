using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Finds the two commits a proof compares.</summary>
/// <param name="commits">Reads the commits.</param>
/// <param name="pulls">What the forge says about the card's pull request.</param>
internal sealed class ProofCommitPairs(IProofCommits commits, ProofPulls pulls)
{
    // a card without a pull request whose old commit is named: the forge has nothing to add
    private static readonly Result<(string? Head, string Base)> _worktree = (null, string.Empty);

    /// <summary>The commits of a card's repair: the pull request's head, or the worktree's commit without one, and the commit before the repair.</summary>
    /// <param name="place">Where the card's work is.</param>
    /// <param name="pr">The card's pull request, or null.</param>
    /// <param name="old">The old commit named by hand, or null for the one the repair branched from.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The pair, or SND-PROOF-002.</returns>
    internal async ValueTask<Result<ProofCommitPair>> Of(CardWorkplace place, string? pr, string? old, CancellationToken cancellationToken)
    {
        var known = pr is null && old is not null ? _worktree : await pulls.Now(place.RepoPath, pr, cancellationToken).ConfigureAwait(false);
        if (known.IsError)
        {
            return SindriErrors.ProofCommitsMissing.With("The forge doesn't say which commits to compare: " + known.Error.Message);
        }

        var (tip, into) = known.Value;
        if (await commits.Find(place.Folder, tip ?? "HEAD", cancellationToken).ConfigureAwait(false) is not { } head)
        {
            return SindriErrors.ProofCommitsMissing.With(tip is null ? "The card's worktree has no commit that can be read" : "The card's worktree doesn't have the pull request's head (fix: git fetch)");
        }

        var before = old is null
            ? await commits.Start(place.Folder, head, into, cancellationToken).ConfigureAwait(false)
            : await commits.Find(place.Folder, old, cancellationToken).ConfigureAwait(false);
        return before is null
            ? SindriErrors.ProofCommitsMissing.With(old is null ? "Git can't say where the repair began (fix: git fetch, or name the old commit with --old)" : "The card's worktree doesn't have that old commit")
            : await Pair(place, before, head, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ProofCommitPair>> Pair(CardWorkplace place, string before, string head, CancellationToken cancellationToken) =>
        string.Equals(before, head, StringComparison.Ordinal) ? SindriErrors.ProofCommitsMissing.With("The card has no commit of its own yet")
        : await commits.Follows(place.Folder, head, before, cancellationToken).ConfigureAwait(false) ? new ProofCommitPair(before, head)
        : SindriErrors.ProofCommitsMissing.With("The new commit doesn't build on that old commit");
}
