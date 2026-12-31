using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>
/// The work of a ProveFix job (issue 7049): takes the card's frozen check, finds the two commits, lets <see cref="ProofRunner"/> make the runs and writes what
/// <see cref="ProofRules"/> says about them. This is the only place a verdict is written.
/// </summary>
/// <param name="cards">The cards.</param>
/// <param name="places">Where the card's work is.</param>
/// <param name="pairs">Finds the two commits.</param>
/// <param name="runner">Makes the runs.</param>
/// <param name="callers">Who asks.</param>
/// <param name="clock">The time.</param>
/// <param name="recorder">Commits the proof and the board event together.</param>
internal sealed class ProveFixService(IBoardCards cards, CardWorkplaces places, ProofCommitPairs pairs,
    ProofRunner runner, ICallerContextAccessor callers, TimeProvider clock, ProofRecorder recorder)
    : IService<ProveFixRequest, ProveFixResult>
{
    public async ValueTask<Result<ProveFixResult>> Handle(ProveFixRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var card = await ProofCards.Find(cards, request.Card, cancellationToken).ConfigureAwait(false);
        if (card.IsError)
        {
            return card.Error;
        }

        var check = await recorder.Store.Check(card.Value.Id, cancellationToken).ConfigureAwait(false);
        if (check.IsError)
        {
            return check.Error;
        }

        if (check.Value is not { } frozen)
        {
            return SindriErrors.ProofNotFound.With("The card has no check yet (fix: sindri board card proof-check <card> --file <check.json>)");
        }

        var place = await places.Of(card.Value.Id, cancellationToken).ConfigureAwait(false);
        if (place.IsError)
        {
            return place.Error;
        }

        return place.Value is { } found
            ? await Prove(frozen, found, (card.Value.PrimaryPr, request.Old), cancellationToken).ConfigureAwait(false)
            : SindriErrors.ProofCommitsMissing.With("No agent of this card has a worktree of its own");
    }

    private async ValueTask<Result<ProveFixResult>> Prove(FrozenProofCheck check, CardWorkplace place, (string? Pr, string? Old) asked, CancellationToken cancellationToken)
    {
        var at = clock.GetUtcNow();   // why here: whatever is pushed from now on is newer than the proof
        var pair = await pairs.Of(place, asked.Pr, asked.Old, cancellationToken).ConfigureAwait(false);
        if (pair.IsError)
        {
            return pair.Error;
        }

        var begun = await recorder.Store.Begin(check.Card, at, cancellationToken).ConfigureAwait(false);
        if (begun.IsError)
        {
            return begun.Error;
        }

        var made = await runner.Run(place.RepoPath, check, pair.Value, cancellationToken).ConfigureAwait(false);
        if (made.IsError)
        {
            return made.Error;
        }

        var finding = ProofRules.Decide(made.Value.Runs);
        var proof = new FixProof(check.Card, check.Hash, pair.Value.Old, pair.Value.New, at, finding.Verdict, finding.Reason, made.Value.Runs, [.. made.Value.Pictures.Keys.Order()])
        {
            Steps = ProofWords.Of(check.Script),
            Provenance = "sindri:fix-check",
            Outcomes = finding.Verdict == ProofVerdict.Fixed
                ? [new ProofOutcome("The frozen check now passes", "Check runs", "3/3 fail", "3/3 pass", "", "proofs.jsonl",
                    ProofOutcomeKind.Objective, ProofOutcomeShape.Invariant)]
                : [],
            OldNamedBy = asked.Old is null ? null : callers.Current?.Actor ?? "unknown",
        };
        return await recorder.Record(proof, made.Value.Pictures, cancellationToken).ConfigureAwait(false);
    }
}
