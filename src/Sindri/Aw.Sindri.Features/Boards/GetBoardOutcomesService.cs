using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reads a board's outcomes from the cards' own rows: no proof file, no git and no forge, so 500 cards cost one read.</summary>
/// <param name="views">The boards and cards.</param>
/// <param name="facts">The heads of the open pull requests, as they were last synced.</param>
/// <param name="status">How new the views are.</param>
[AwQuery]
internal sealed class GetBoardOutcomesService(IBoardViewReader views, IReviewFacts facts, IProjectorStatus status)
    : IService<GetBoardOutcomesRequest, GetBoardOutcomesResponse>
{
    public async ValueTask<Result<GetBoardOutcomesResponse>> Handle(GetBoardOutcomesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!BoardId.TryFrom(request.Board, out var id))
        {
            return SindriErrors.InvalidInput.With($"'{request.Board}' is not a board id");
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, id.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError || board.Value is null)
        {
            return board.IsError ? board.Error : SindriErrors.BoardNotFound.With($"No board {id.Value} (sindri board list shows them)");
        }

        var cards = await views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.Board, id.Value, cancellationToken).ConfigureAwait(false);
        if (cards.IsError)
        {
            return cards.Error;
        }

        var heads = await Heads(cancellationToken).ConfigureAwait(false);
        List<BoardCardOutcome> outcomes =
        [
            .. cards.Value.Where(c => !c.Removed && board.Value.Shows(c.Id)).Select(c => Of(c, heads))
                .OrderByDescending(static o => o.RecordedAt ?? DateTimeOffset.MinValue).ThenBy(static o => o.Card.Value, StringComparer.Ordinal),
        ];
        int Count(BoardProofStatus wanted) => outcomes.Count(o => o.Status == wanted);
        return new GetBoardOutcomesResponse(status.Current.AsOf, id, board.Value.ClosePolicy, board.Value.AutoMergeProven,
            Count(BoardProofStatus.Proven), Count(BoardProofStatus.Unproven),
            Count(BoardProofStatus.Stale), Count(BoardProofStatus.SubjectivePending), outcomes)
        {
            ExemptCount = Count(BoardProofStatus.Exempt),
        };
    }

    // why a failed read is no heads: the merge and the proof step look at the live head themselves, and this list is for reading
    private async ValueTask<Dictionary<string, string>> Heads(CancellationToken cancellationToken)
    {
        var open = await facts.OpenPulls(cancellationToken).ConfigureAwait(false);
        var heads = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pull in open.IsSuccess ? open.Value : [])
        {
            if (pull.HeadSha is { } head)
            {
                heads[BoardPr.Format(pull.Repo, pull.Number)] = head;
            }
        }

        return heads;
    }

    private static BoardCardOutcome Of(BoardCardRow card, Dictionary<string, string> heads)
    {
        var line = new BoardCardOutcome(card.Id, card.Title, card.Column, card.Archived, BoardProofStatus.Unproven, card.PrimaryPr);
        if (BoardCardExemptions.Holds(card.ProofPolicy, card.PrimaryPr is { } pr ? heads.GetValueOrDefault(pr) : null))
        {
            return line with { Status = BoardProofStatus.Exempt, HeadCommit = card.ProofPolicy?.ExemptHead, Provenance = ProofSources.OwnerExempt };
        }

        return card.ProofSummary is not { } proof
            ? line
            : line with
            {
                Status = StatusOf(card, proof, heads),
                HeadCommit = proof.HeadCommit,
                Outcome = proof.PrimaryOutcome,
                OutcomeCount = proof.OutcomeCount,
                HasPictures = proof.HasPictures,
                Provenance = proof.Provenance,
                RecordedAt = proof.RecordedAt,
                Verdict = proof.Verdict,
            };
    }

    private static BoardProofStatus StatusOf(BoardCardRow card, BoardCardProofSummary proof, Dictionary<string, string> heads) =>
        !proof.TerminalProven && card.PrimaryPr is { } pr && heads.TryGetValue(pr, out var head)
            && !string.Equals(head, proof.HeadCommit, StringComparison.OrdinalIgnoreCase)
            ? BoardProofStatus.Stale
        : proof.Verdict != ProofVerdict.Fixed || proof.ObjectiveCount == 0 ? BoardProofStatus.Unproven
        : proof.NeedsSubjectiveSignoff && !proof.TerminalProven ? BoardProofStatus.SubjectivePending
        : BoardProofStatus.Proven;
}
