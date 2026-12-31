using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Says of each card's latest run what the column the card stands in means for it.</summary>
internal static class CardRunPlaces
{
    // says of each failed run on a done card whether it is old news, and of each run that did not do the work whether the card moved since
    internal static async ValueTask<Result<List<BoardCardView>>> Mark(List<BoardCardView> cards, IBoardViewReader views, CancellationToken cancellationToken)
    {
        var marked = new List<BoardCardView>(cards.Count);
        foreach (var card in cards)
        {
            var placed = await Place(card, views, cancellationToken).ConfigureAwait(false);
            if (placed.IsError)
            {
                return placed.Error;
            }

            marked.Add(placed.Value);
        }

        return marked;
    }

    private static async ValueTask<Result<BoardCardView>> Place(BoardCardView card, IBoardViewReader views, CancellationToken cancellationToken)
    {
        if (card.LatestRun is not { } run)
        {
            return card;
        }

        var undone = string.Equals(run.Status, RunWords.Of(WorkflowRunStatus.Succeeded), StringComparison.Ordinal) && run.Outcome is { } said && !said.SaysDone();
        var failedDone = BoardDoneColumn.Is(card.Card.Column) && string.Equals(run.Status, RunWords.Of(WorkflowRunStatus.Failed), StringComparison.Ordinal);
        if (!undone && !failedDone)
        {
            return card;
        }

        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Card.Id.Value, cancellationToken).ConfigureAwait(false);
        if (lines.IsError)
        {
            return lines.Error;
        }

        return card with
        {
            LatestRun = undone
                ? run with { MovedSince = run.StartedAt < Entered(card.Card.Column, lines.Value) }
                : run with { BeforeDone = run.StartedAt < BoardDoneColumn.Since(card.Card, lines.Value) },
        };
    }

    // when the card came into the column it stands in; null when the history doesn't say
    private static DateTimeOffset? Entered(string column, IEnumerable<BoardCardHistoryRow> lines)
    {
        DateTimeOffset? entered = null;
        foreach (var line in lines.Where(static l => l.Column is not null).OrderBy(static l => l.Sequence))
        {
            entered = string.Equals(line.Column, column, StringComparison.OrdinalIgnoreCase) ? entered ?? line.At : null;
        }

        return entered;
    }
}
