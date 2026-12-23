using Aw.Kernel;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The workflow runs of every card (issue 6000). A board read and a card read each need the runs of a few cards, and the workflow-runs view holds every run ever made,
/// so the rows are read and their triggers parsed once, then kept while the view's mark stays the same. Each read asks the view for its mark, one small query:
/// a write or a removal moves it, and the next read lists the rows again. Nothing here is older than the views.
/// </summary>
internal sealed class CardRunIndex
{
    private Kept? _kept;

    /// <summary>The runs of every card.</summary>
    /// <param name="views">The workflow-runs view.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The runs by card, or the error of a read.</returns>
    internal async ValueTask<Result<CardRunLookup>> Read(IViewReader views, CancellationToken cancellationToken)
    {
        var mark = await views.Mark(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (mark.IsError)
        {
            return mark.Error;
        }

        if (Volatile.Read(ref _kept) is { } kept && string.Equals(kept.Mark, mark.Value, StringComparison.Ordinal))
        {
            return kept.Runs;
        }

        var fresh = await Fresh(views, cancellationToken).ConfigureAwait(false);
        if (fresh.IsError)
        {
            return fresh;
        }

        // why: the rows were read after the mark, so a write in between makes them newer than it; they are kept only when the mark did not move
        var after = await views.Mark(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (after.IsSuccess && string.Equals(after.Value, mark.Value, StringComparison.Ordinal))
        {
            Volatile.Write(ref _kept, new Kept(mark.Value, fresh.Value));
        }

        return fresh;
    }

    /// <summary>The runs of every card, read from the view now and not kept.</summary>
    /// <param name="views">The workflow-runs view.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The runs by card, or the read's error.</returns>
    internal static async ValueTask<Result<CardRunLookup>> Fresh(IViewReader views, CancellationToken cancellationToken)
    {
        var listed = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var byCard = new Dictionary<string, List<WorkflowRunRow>>(StringComparer.Ordinal);
        foreach (var run in listed.Value)
        {
            if (string.Equals(run.Mode, WorkflowRunMode.Test, StringComparison.Ordinal) || CardBoundRun.CardOf(run.Trigger) is not { } card)
            {
                continue;
            }

            if (!byCard.TryGetValue(card.Value, out var runs))
            {
                runs = [];
                byCard[card.Value] = runs;
            }

            runs.Add(run);
        }

        return new CardRunLookup(byCard);
    }

    private sealed record Kept(string Mark, CardRunLookup Runs);
}
