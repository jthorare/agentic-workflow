using System.Security.Cryptography;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Accepts new pictures of a card's proof. The picture must be the very one that the proof in the ledger names.</summary>
/// <param name="callers">The caller.</param>
/// <param name="store">The proof's pictures.</param>
/// <param name="baselines">The accepted pictures.</param>
/// <param name="gate">The card's lock.</param>
/// <param name="ledger">Records it.</param>
internal sealed class AcceptProofBaselineService(
    ICallerContextAccessor callers, IProofStore store, IProofBaselines baselines, ICardAutomationGate gate, BoardProofLedger ledger)
    : IService<AcceptProofBaselineRequest, AcceptProofBaselineResponse>
{
    public async ValueTask<Result<AcceptProofBaselineResponse>> Handle(AcceptProofBaselineRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessPerson(callers, "accepting a new picture") is { } refused)
        {
            return refused;
        }

        var card = BoardCardCalls.Card(request.Card);
        return card.IsError ? card.Error
            : request.AcceptAll == (request.BaselineKey is not null)
                ? SindriErrors.InvalidInput.With("name one screen with baselineKey, or accept every screen with acceptAll")
            : await gate.Automated(card.Value, (row, ct) => Accept(row, request, ct), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<AcceptProofBaselineResponse>> Accept(BoardCardRow card, AcceptProofBaselineRequest request,
        CancellationToken cancellationToken)
    {
        if (ledger.Problem() is { } stopped)
        {
            return stopped;
        }

        if (card.ProofSummary is not { Verdict: ProofVerdict.Fixed } proof
            || !string.Equals(proof.HeadCommit, request.Head, StringComparison.OrdinalIgnoreCase))
        {
            return SindriErrors.ProofHeadMismatch.With("The card's newest proof is not a passing one of that commit "
                + "(fix: look at the newest proof, then accept its pictures)");
        }

        if (card.PrimaryPr is not { } primary || !BoardPr.TryParse(primary, out var repo, out _))
        {
            return SindriErrors.ProofHeadMismatch.With("The card has no pull request, so nothing says which repository the picture is of");
        }

        var wanted = Wanted(proof, request);
        if (wanted.Count == 0)
        {
            return SindriErrors.ProofBaselineNotEligible.With(
                "No such screen waits for a yes: it is accepted already, did not change, has layout faults, does not look right or has no picture");
        }

        var pictures = await Pictures(card, wanted, cancellationToken).ConfigureAwait(false);
        return pictures.IsError ? pictures.Error
            : await Keep(card, proof.HeadCommit, repo, pictures.Value, cancellationToken).ConfigureAwait(false);
    }

    // the screens the request names that wait for a yes
    private static List<ProofVisualBaselineSummary> Wanted(BoardCardProofSummary proof, AcceptProofBaselineRequest request) =>
        [.. (proof.VisualBaselines ?? []).Where(v => v.CanAccept() && (request.AcceptAll || v.BaselineKey == request.BaselineKey))];

    // why all are read before the first is written: one wrong picture then leaves every screen as it was
    private async ValueTask<Result<List<(ProofVisualBaselineSummary Visual, ReadOnlyMemory<byte> Png)>>> Pictures(
        BoardCardRow card, List<ProofVisualBaselineSummary> wanted, CancellationToken cancellationToken)
    {
        List<(ProofVisualBaselineSummary, ReadOnlyMemory<byte>)> pictures = [];
        foreach (var visual in wanted)
        {
            var read = await store.Picture(card.Id, ProofSide.New, visual.BaselineKey, cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;
            }

            if (read.Value is not { } png)
            {
                return SindriErrors.ProofNotFound.With($"The picture of '{visual.BaselineKey}' is gone (fix: run the proof again)");
            }

            if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(png.Span)), visual.AfterSha256, StringComparison.Ordinal))
            {
                return SindriErrors.ProofHeadMismatch.With($"The picture of '{visual.BaselineKey}' is not the one that was proven (fix: run the proof again)");
            }

            pictures.Add((visual, png));
        }

        return pictures;
    }

    private async ValueTask<Result<AcceptProofBaselineResponse>> Keep(
        BoardCardRow card, string head, string repo, List<(ProofVisualBaselineSummary Visual, ReadOnlyMemory<byte> Png)> pictures,
            CancellationToken cancellationToken)
    {
        List<string> accepted = [];
        foreach (var (visual, png) in pictures)
        {
            var replaced = await baselines.Accept(repo, visual.BaselineKey, png, cancellationToken).ConfigureAwait(false);
            if (replaced.IsError)
            {
                return replaced.Error;
            }

            var digest = visual.AfterSha256 ?? string.Empty;
            var payload = new BoardCardProofBaselineAccepted(
                card.Id, head, visual.BaselineKey, digest, replaced.Value, visual.DiffScore, callers.Current?.Actor ?? string.Empty);
            var written = await ledger.Append(
                EventTypes.BoardCardProofBaselineAccepted, $"{card.Id.Value}:{head}:{visual.BaselineKey}:{digest}", payload,
                    cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return written.Error;
            }

            accepted.Add(visual.BaselineKey);
        }

        return new AcceptProofBaselineResponse(card.Id, head, accepted);
    }
}
