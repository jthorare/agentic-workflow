using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.ListDecisions;

/// <summary>
/// The open workflow questions for the pending list (issue 5864). A question is a 'needs_you' row, not a row of the 'decisions' view; the projection drops it once it
/// is answered, its node ends or its run ends, so every row there is open.
/// </summary>
internal static class PendingQuestions
{
    /// <summary>The open questions, oldest first; only those of <paramref name="item"/>'s runs when one is named.</summary>
    /// <param name="views">The views.</param>
    /// <param name="runs">The runs, for the item a question's run works for.</param>
    /// <param name="item">The item to keep, or null for all.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The questions, or the view's error.</returns>
    internal static async ValueTask<Result<List<WorkflowQuestionView>>> Read(IViewReader views, IWorkflowRunStore runs, ItemId? item, CancellationToken cancellationToken)
    {
        var records = await views.List<NeedsYouRowRecord>(ViewNames.NeedsYou, cancellationToken).ConfigureAwait(false);
        if (records.IsError)
        {
            return records.Error;
        }

        var questions = new List<WorkflowQuestionView>();
        foreach (var record in records.Value.Where(static r => r.Row.Kind == NeedsYouKind.Question).OrderBy(static r => r.Row.Since).ThenBy(static r => r.Row.Id.Value, StringComparer.Ordinal))
        {
            if (WorkflowQuestionRef.Of(record.Row.Id.Value) is not { } ask)
            {
                continue;
            }

            var worked = await RunItem.Of(runs, views, ask.Run, cancellationToken).ConfigureAwait(false);
            if (item is null || worked?.Id == item)
            {
                questions.Add(View(record.Row, ask, worked));
            }
        }

        return questions;
    }

    private static WorkflowQuestionView View(NeedsYouRow asked, WorkflowQuestionRef ask, ItemRow? item)
    {
        var loop = ask.Item is { } position ? string.Create(CultureInfo.InvariantCulture, $" --item {position}") : string.Empty;
        return new WorkflowQuestionView(ask.Run, ask.Workflow, ask.Node, ask.Item, item?.Id, asked.Repo ?? item?.Repo, asked.Title, asked.Reason, asked.Since,
            $"sindri answer {ask.Run.Value}/{ask.Node.Value}{loop} [--text <text>] [--choice <choice>]");
    }
}
