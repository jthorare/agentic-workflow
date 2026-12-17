using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Answers;

/// <summary>
/// What the ledger and the needs-you view say of the question an answer is for: the workflow that waits for a loop item's answer.
/// A run's node asks once per item, so the question and its answer each have one known key and nothing is scanned.
/// </summary>
/// <param name="views">The needs-you rows.</param>
/// <param name="ledger">The 'workflow.question' and 'workflow.answered' events.</param>
/// <param name="events">Reads a payload.</param>
public sealed class QuestionAsks(IViewReader views, ILedgerReader ledger, EventFactory events)
{
    /// <summary>The ledger key of one question's event: '&lt;type&gt;:&lt;run&gt;:&lt;node&gt;' and ':&lt;item&gt;' inside a loop.</summary>
    /// <param name="type">'workflow.question' or 'workflow.answered'.</param>
    /// <param name="answer">The answer: its run, node and item name the question.</param>
    /// <returns>The key.</returns>
    public static string Key(string type, GraphAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return answer.Item is { } item
            ? string.Create(CultureInfo.InvariantCulture, $"{type}:{answer.Run.Value}:{answer.Node.Value}:{item}")
            : $"{type}:{answer.Run.Value}:{answer.Node.Value}";
    }

    /// <summary>The workflow that waits for the answer: null for a node outside a loop (the run's own workflow), else the batch child the item's question recorded.</summary>
    /// <param name="answer">The answer.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The workflow's id or null, or SND-GRAPH-130 when the item asked nothing or is answered.</returns>
    public async ValueTask<Result<string?>> Batch(GraphAnswer answer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (answer.Item is not { } item)
        {
            return (string?)null;
        }

        if (item < 1)
        {
            return SindriErrors.InvalidInput.With($"the item is {item.ToString(CultureInfo.InvariantCulture)}; items of a loop count from 1");
        }

        var row = await views.Get<NeedsYouRowRecord>(ViewNames.NeedsYou, NeedsYouRowIds.WorkflowQuestion(answer.Run, answer.Node, item).Value, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        // why: the view is the cheap first read, but the projector may not have folded the question yet; the ledger is the truth
        var batch = row.Value is { } seen ? Results.Success(seen.BatchWorkflow) : await FromLedger(answer, cancellationToken).ConfigureAwait(false);
        return batch.IsError || batch.Value is not null
            ? batch
            : SindriErrors.GraphNotWaiting.With($"'{answer.Node.Value}' asked nothing for item {item.ToString(CultureInfo.InvariantCulture)} (or it was answered already)");
    }

    // The batch workflow the item's 'workflow.question' names, or null when it asked nothing or its 'workflow.answered' is there.
    private async ValueTask<Result<string?>> FromLedger(GraphAnswer answer, CancellationToken cancellationToken)
    {
        var answered = await ledger.ByKey(Key(EventTypes.WorkflowAnswered, answer), cancellationToken).ConfigureAwait(false);
        if (answered.IsError || answered.Value is not null)
        {
            return answered.IsError ? answered.Error : (string?)null;
        }

        var asked = await ledger.ByKey(Key(EventTypes.WorkflowQuestion, answer), cancellationToken).ConfigureAwait(false);
        if (asked.IsError || asked.Value is null)
        {
            return asked.IsError ? asked.Error : (string?)null;
        }

        var payload = events.Payload<WorkflowQuestionPayload>(asked.Value);
        return payload.IsError ? payload.Error : payload.Value.BatchWorkflow;
    }
}
