using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Reads a card's newest proof and says, new each time, whether it still belongs to the card's commit and check.</summary>
/// <param name="cards">The cards.</param>
/// <param name="store">The checks and proofs.</param>
/// <param name="places">Where the card's work is.</param>
/// <param name="commits">Reads the worktree's commit.</param>
/// <param name="pulls">What is stored of the card's pull request.</param>
internal sealed class GetFixProofService(IBoardCards cards, IProofStore store, CardWorkplaces places, IProofCommits commits, ProofPulls pulls) : IService<GetFixProofRequest, GetFixProofResponse>
{
    public async ValueTask<Result<GetFixProofResponse>> Handle(GetFixProofRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var card = await ProofCards.Find(cards, request.Card, cancellationToken).ConfigureAwait(false);
        if (card.IsError)
        {
            return card.Error;
        }

        var check = await store.Check(card.Value.Id, cancellationToken).ConfigureAwait(false);
        if (check.IsError)
        {
            return check.Error;
        }

        var history = await store.History(card.Value.Id, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        return await Answer(card.Value, check.Value, history.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<GetFixProofResponse>> Answer(BoardCardRow card, FrozenProofCheck? check, ProofHistory history, CancellationToken cancellationToken)
    {
        var hash = check?.Hash;
        var words = check is null ? [] : ProofWords.Of(check.Script);
        var tally = history is { Starts: 0, Proofs.Count: 0 } ? null : ProofTally.Of(history);
        if (history.Newest is not { } newest)
        {
            return new GetFixProofResponse(hash, words, Proof: null, Age: null, tally);
        }

        var summary = card.ProofSummary;
        var proof = WithAccepted(newest, summary);
        if (summary is { TerminalProven: true } && proof.Verdict == ProofVerdict.Fixed && summary.Matches(proof))
        {
            return new GetFixProofResponse(hash, words, proof, ProofAge.Current, tally) { Evidence = store.Evidence(proof) };
        }

        var head = await Head(card, cancellationToken).ConfigureAwait(false);
        return head.IsError ? head.Error
            : new GetFixProofResponse(hash, words, proof, proof.AgeAt(CurrentDigest(proof, summary, hash), head.Value), tally)
            {
                Evidence = store.Evidence(proof),
            };
    }

    // why from the card: what a person accepted is in the ledger, and the file is never changed
    private static FixProof WithAccepted(FixProof newest, BoardCardProofSummary? summary) =>
        summary?.VisualBaselines is { } visuals && summary.Matches(newest) ? newest with { VisualBaselines = visuals } : newest;

    private static string? CurrentDigest(FixProof proof, BoardCardProofSummary? summary, string? hash) =>
        proof.Kind == ProofKind.VerificationPack ? summary?.Digest : hash;

    // the card's commit now: the pull request's head when there is one, else the worktree's commit; null when nothing says it
    private async ValueTask<Result<string?>> Head(BoardCardRow card, CancellationToken cancellationToken)
    {
        if (card.PrimaryPr is { } pr)
        {
            // An update timestamp cannot establish that the card still points at the tested commit.
            return Results.Success(await pulls.Stored(pr, cancellationToken).ConfigureAwait(false));
        }

        var place = await places.Of(card.Id, cancellationToken).ConfigureAwait(false);
        return place.IsError ? place.Error
            : Results.Success(place.Value is { } found ? await commits.Find(found.Folder, "HEAD", cancellationToken).ConfigureAwait(false) : null);
    }
}
