using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.PrCheckout;

/// <summary>Reads a card's pull requests: the one it shows and every one that was linked to it.</summary>
/// <param name="runs">Finds the run's card.</param>
/// <param name="views">The card and its history.</param>
[AwService(AwServiceLifetime.Scoped, typeof(ICardPullNames))]
internal sealed class CardPullNames(IWorkflowRunStore runs, IViewReader views) : ICardPullNames
{
    public async ValueTask<Result<IReadOnlyList<string>>> Of(WorkflowRunId run, CancellationToken cancellationToken)
    {
        var started = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        if (started.IsError)
        {
            return started.Error;
        }

        if (CardBoundRun.CardOf(started.Value?.Trigger) is not { } card)
        {
            return Results.Success<IReadOnlyList<string>>([]);
        }

        var row = await views.Get<BoardCardRow>(ViewNames.BoardCards, card.Value, cancellationToken).ConfigureAwait(false);
        var history = row.IsError ? row.Error : await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Value, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        var linked = history.Value.Where(static l => l.IsHold()).Select(static l => l.Target).OfType<string>()
            .Where(static t => string.Equals(BoardCardTarget.Kind(t), "pr", StringComparison.Ordinal)).Select(BoardCardTarget.Reference);
        return Results.Success<IReadOnlyList<string>>([.. linked.Prepend(row.Value?.PrimaryPr).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)]);
    }
}
