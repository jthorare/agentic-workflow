using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Core.Boards;

public sealed partial class BoardNumbersFold
{
    private readonly Dictionary<string, string> _heads = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<BoardNumbersCard>> _byPr = new(StringComparer.OrdinalIgnoreCase);

    private void Primary(BoardNumbersCard card, string? pr)
    {
        if (card.PrimaryPr is { } old)
        {
            _ = _byPr[old].Remove(card);
        }

        card.Proof = card.Proof?.Rebound(card.PrimaryPr, pr);
        card.PrimaryPr = pr;
        Bound(card, pr);
        if (pr is not null)
        {
            if (!_byPr.TryGetValue(pr, out var cards))
            {
                _byPr[pr] = cards = [];
            }

            _ = cards.Add(card);
        }
    }

    private bool Stale(BoardNumbersCard card, BoardCardProofSummary proof) =>
        !proof.TerminalProven && card.PrimaryPr is { } pr && _heads.TryGetValue(pr, out var head)
        && !string.Equals(head, proof.HeadCommit, StringComparison.OrdinalIgnoreCase);

    private bool Exempt(BoardNumbersCard card) =>
        BoardCardExemptions.Holds(card.ProofPolicy, card.PrimaryPr is { } pr ? _heads.GetValueOrDefault(pr) : null);

    private BoardProofNumbers Proofs(List<BoardNumbersCard> cards, bool named)
    {
        var stale = 0;
        var pending = 0;
        var exempt = 0;
        List<BoardCardProofSummary> proven = [];
        foreach (var card in cards)
        {
            if (Exempt(card))
            {
                exempt++;
                continue;
            }

            if (card.Proof is not { } proof)
            {
                continue;
            }

            if (Stale(card, proof))
            {
                stale++;
            }
            else if (proof.NeedsSubjectiveSignoff)
            {
                pending++;
            }
            else if (proof.Verdict == ProofVerdict.Fixed && proof.ObjectiveCount > 0)
            {
                proven.Add(proof);
            }
        }

        var outcomes = proven.OrderByDescending(static p => p.RecordedAt).Select(static p => p.PrimaryOutcome).OfType<ProofOutcome>();
        return new BoardProofNumbers(proven.Count, cards.Count - proven.Count - stale - exempt, stale,
            proven.Count(static p => p.PrimaryOutcome?.Shape == ProofOutcomeShape.MetricDelta), pending,
            named ? [.. outcomes.Take(3)] : null)
        {
            Exempt = exempt,
        };
    }
}
