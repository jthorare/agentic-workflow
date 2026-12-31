using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Sindri moves a card to Done once (issue 6811): whatever says the card is finished, a closed issue or a merged pull request, a card that was moved there on its own and then taken out
/// by a person or reopened stays where it was put. A move by a person before that says nothing.
/// </summary>
internal static class SentToDone
{
    internal static bool AndTakenOut(IReadOnlyList<BoardCardHistoryRow> history, IReadOnlyList<string> columns)
    {
        var done = BoardDoneColumn.Of(columns);
        var sent = history
            .Where(l => l.Change == BoardCardChange.Moved && !BoardAutoChain.IsPerson(l.Actor) && string.Equals(l.Column, done, StringComparison.OrdinalIgnoreCase))
            .MinBy(static l => l.Sequence);
        return sent is { Sequence: var first }
            && history.Any(l => l.Sequence > first && (l.Change == BoardCardChange.Reopened || (l.Change == BoardCardChange.Moved && BoardAutoChain.IsPerson(l.Actor))));
    }
}
