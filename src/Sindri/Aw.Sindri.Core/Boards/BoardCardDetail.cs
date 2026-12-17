namespace Aw.Sindri.Core.Boards;

/// <summary>A card with everything it ever had (issue 5247).</summary>
/// <param name="Card">The card: its source, primary PR, open link conflicts and last reopen.</param>
/// <param name="Links">Every PR, run, session, branch and piece of evidence it holds, oldest first; a replaced PR is still here, with <see cref="BoardCardLinkView.Primary"/> false.</param>
/// <param name="History">Every change, oldest first.</param>
public sealed record BoardCardDetail(BoardCardRow Card, IReadOnlyList<BoardCardLinkView> Links, IReadOnlyList<BoardCardHistoryRow> History)
{
    /// <summary>The detail of <paramref name="card"/> from its history lines.</summary>
    /// <param name="card">The card.</param>
    /// <param name="lines">Its history lines, in any order.</param>
    /// <returns>The detail.</returns>
    public static BoardCardDetail Of(BoardCardRow card, IEnumerable<BoardCardHistoryRow> lines)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(lines);
        BoardCardHistoryRow[] history = [.. lines.OrderBy(static l => l.Sequence)];
        var primary = card.PrimaryPr is null ? null : BoardCardTarget.OfPr(card.PrimaryPr);
        BoardCardLinkView[] links =
        [
            .. history.Where(static l => l.IsHold()).GroupBy(static l => l.Target ?? string.Empty, StringComparer.Ordinal).Select(g => g.First())
                .Select(l => new BoardCardLinkView(BoardCardTarget.Kind(l.Target ?? string.Empty), BoardCardTarget.Reference(l.Target ?? string.Empty), l.At, l.From, string.Equals(l.Target, primary, StringComparison.Ordinal))),
        ];
        return new BoardCardDetail(card, links, history);
    }
}
