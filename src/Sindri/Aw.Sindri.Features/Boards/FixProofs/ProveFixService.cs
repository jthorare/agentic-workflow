using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>
/// The work of a ProveFix job (issue 7049): takes the card's frozen check, finds the two commits, lets <see cref="ProofRunner"/> make the runs and writes what
/// <see cref="ProofRules"/> says about them. This is the only place a verdict is written.
/// </summary>
/// <param name="cards">The cards.</param>
/// <param name="places">Where the card's work is.</param>
/// <param name="commits">Reads the commits.</param>
/// <param name="runner">Makes the runs.</param>
/// <param name="store">The checks and proofs.</param>
/// <param name="clock">The time.</param>
internal sealed class ProveFixService(IBoardCards cards, CardWorkplaces places, IProofCommits commits, ProofRunner runner, IProofStore store, TimeProvider clock) : IService<ProveFixRequest, ProveFixResult>
{
    public async ValueTask<Result<ProveFixResult>> Handle(ProveFixRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var card = await ProofCards.Find(cards, request.Card, cancellationToken).ConfigureAwait(false);
        if (card.IsError)
        {
            return card.Error;
        }

        var check = await store.Check(card.Value, cancellationToken).ConfigureAwait(false);
        if (check.IsError)
        {
            return check.Error;
        }

        if (check.Value is not { } frozen)
        {
            return SindriErrors.ProofNotFound.With("The card has no check yet (fix: sindri board card proof-check <card> --file <check.json>)");
        }

        var place = await places.Of(card.Value, cancellationToken).ConfigureAwait(false);
        if (place.IsError)
        {
            return place.Error;
        }

        return place.Value is { } found
            ? await Prove(frozen, found, request.Old, cancellationToken).ConfigureAwait(false)
            : SindriErrors.ProofCommitsMissing.With("No agent of this card has a worktree of its own");
    }

    private async ValueTask<Result<ProveFixResult>> Prove(FrozenProofCheck check, CardWorkplace place, string? old, CancellationToken cancellationToken)
    {
        var pair = await Pair(place, old, cancellationToken).ConfigureAwait(false);
        if (pair.IsError)
        {
            return pair.Error;
        }

        var made = await runner.Run(place.RepoPath, check.Script, pair.Value, cancellationToken).ConfigureAwait(false);
        if (made.IsError)
        {
            return made.Error;
        }

        var finding = ProofRules.Decide(made.Value.Runs);
        var proof = new FixProof(check.Card, check.Hash, pair.Value.Old, pair.Value.New, clock.GetUtcNow(), finding.Verdict, finding.Reason, made.Value.Runs, [.. made.Value.Pictures.Keys.Order()]);
        var added = await store.Add(proof, made.Value.Pictures, cancellationToken).ConfigureAwait(false);
        return added.IsError ? added.Error : new ProveFixResult(proof);
    }

    private async ValueTask<Result<ProofCommitPair>> Pair(CardWorkplace place, string? old, CancellationToken cancellationToken)
    {
        if (await commits.Find(place.Folder, "HEAD", cancellationToken).ConfigureAwait(false) is not { } head)
        {
            return SindriErrors.ProofCommitsMissing.With("The card's worktree has no commit that can be read");
        }

        var before = old is null
            ? await commits.Start(place.Folder, head, cancellationToken).ConfigureAwait(false)
            : await commits.Find(place.Folder, old, cancellationToken).ConfigureAwait(false);
        if (before is null)
        {
            return SindriErrors.ProofCommitsMissing.With(old is null ? "Git can't say where the card's branch began (fix: name the old commit with --old)" : "The card's worktree doesn't have that old commit");
        }

        return string.Equals(before, head, StringComparison.Ordinal) ? SindriErrors.ProofCommitsMissing.With("The card has no commit of its own yet")
            : await commits.Follows(place.Folder, head, before, cancellationToken).ConfigureAwait(false) ? new ProofCommitPair(before, head)
            : SindriErrors.ProofCommitsMissing.With("The new commit doesn't build on that old commit");
    }
}
