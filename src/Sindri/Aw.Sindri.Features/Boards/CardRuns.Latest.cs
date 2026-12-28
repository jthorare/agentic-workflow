using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

internal static partial class CardRuns
{
    // each card's run to show: the newest the views hold, or the one that waits for its turn
    private static async ValueTask<Result<(CardRunLookup Runs, Dictionary<string, WorkflowRunRow> ByCard)>> Latest(
        IReadOnlyList<BoardCardView> cards,
        CardRunProgressReader? progress,
        IViewReader views,
        CancellationToken cancellationToken)
    {
        var runs = await ReadRuns(progress, views, cancellationToken).ConfigureAwait(false);
        if (runs.IsError)
        {
            return runs.Error;
        }

        var byCard = IndexLatest(cards, runs.Value);
        if (await ReadWaiting(byCard, cards, progress, cancellationToken).ConfigureAwait(false) is { } unread)
        {
            return unread;
        }

        return (runs.Value, byCard);
    }

    private static async ValueTask<Error?> ReadWaiting(
        Dictionary<string, WorkflowRunRow> latestByCard,
        IReadOnlyList<BoardCardView> cards,
        CardRunProgressReader? progress,
        CancellationToken cancellationToken)
    {
        if (progress is null)
        {
            return null;
        }

        var waiting = await progress.Waiting(cancellationToken).ConfigureAwait(false);
        if (waiting.IsError)
        {
            return waiting.Error;
        }

        AddWaiting(latestByCard, cards, waiting.Value);
        return null;
    }

    // why: a card whose run works shows that run; one that only waits shows the wait
    private static void AddWaiting(Dictionary<string, WorkflowRunRow> latestByCard, IReadOnlyList<BoardCardView> cards, IReadOnlyList<WorkflowRunRow> waiting)
    {
        var onBoard = cards.Select(static c => c.Card.Id.Value).ToHashSet(StringComparer.Ordinal);
        foreach (var run in waiting)
        {
            if (CardBoundRun.CardOf(run.Trigger) is { } card && onBoard.Contains(card.Value)
                && !(latestByCard.TryGetValue(card.Value, out var shown) && RunWords.IsActive(shown.Status)))
            {
                latestByCard[card.Value] = run;
            }
        }
    }
}
