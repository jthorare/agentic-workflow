namespace Aw.Sindri.Core.CardContracts;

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
        // why: a line that holds names a target (IsHold)
        BoardCardLinkView[] links =
        [
            .. history.Where(static l => l.IsHold() && BoardCardTarget.Kind(l.Target!) != BoardCardTarget.SourceWord).GroupBy(static l => l.Target ?? string.Empty, StringComparer.Ordinal).Select(g => Link(g, primary)),
        ];
        return new BoardCardDetail(card, links, history);
    }

    private static BoardCardLinkView Link(IGrouping<string, BoardCardHistoryRow> group, string? primary)
    {
        BoardCardHistoryRow? first = null;
        string? from = null;
        foreach (var line in group)
        {
            first ??= line;
            from ??= line.From;
        }

        // why: GroupBy only yields non-empty groups
        var held = first!;
        var target = held.Target ?? string.Empty;
        return new BoardCardLinkView(BoardCardTarget.Kind(target), BoardCardTarget.Reference(target), held.At, from, string.Equals(target, primary, StringComparison.Ordinal));
    }
}
