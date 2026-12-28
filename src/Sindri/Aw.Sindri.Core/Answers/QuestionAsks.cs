using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Answers;

/// <summary>
/// What the ledger and the needs-you view say of the question an answer is for: the workflow that waits for a loop item's answer, and whether the question the person saw is still the one that is asked.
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
        return Key(type, answer.Run, answer.Node, answer.Item);
    }

    /// <summary>The ledger key of one question's event: '&lt;type&gt;:&lt;run&gt;:&lt;node&gt;' and ':&lt;item&gt;' inside a loop.</summary>
    /// <param name="type">'workflow.question' or 'workflow.answered'.</param>
    /// <param name="run">The workflow run.</param>
    /// <param name="node">The asking node.</param>
    /// <param name="item">The loop item position, counted from 1, or null outside a loop.</param>
    /// <returns>The key.</returns>
    public static string Key(string type, WorkflowRunId run, NodeId node, int? item = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(type);
        return item is { } at
            ? string.Create(CultureInfo.InvariantCulture, $"{type}:{run.Value}:{node.Value}:{at}")
            : $"{type}:{run.Value}:{node.Value}";
    }

    /// <summary>The question the node of <paramref name="answer"/> asked and nobody answered, else null. The ledger alone says so: an 'ask_owner' node stays 'running' while it waits (issue 5813).</summary>
    /// <param name="answer">The run, node and item.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The question, null, or a failed read's error.</returns>
    public async ValueTask<Result<AskedQuestion?>> Open(GraphAnswer answer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var latest = await Latest(ledger, answer.Run, answer.Node, answer.Item, cancellationToken).ConfigureAwait(false);
        if (latest.IsError || latest.Value.Round == 0)
        {
            return latest.IsError ? latest.Error : (AskedQuestion?)null;
        }

        var (asked, round) = latest.Value;
        var answered = await ledger.ByKey(RoundKey(EventTypes.WorkflowAnswered, answer, round), cancellationToken).ConfigureAwait(false);
        if (answered.IsError)
        {
            return answered.Error;
        }

        if (answered.Value is not null)
        {
            return (AskedQuestion?)null;
        }

        // why: a round above 0 is one Latest found an event for
        var found = asked!;
        var payload = events.Payload<WorkflowQuestionPayload>(found);
        return payload.IsError ? payload.Error : new AskedQuestion(found.Sequence, payload.Value) { Round = round };
    }

    /// <summary>Which of <paramref name="page"/> the list routes serve as waiting: a run stored as running with a step whose question is open (issue 5895).</summary>
    /// <param name="asks">Reads the questions; null reads no run as waiting.</param>
    /// <param name="runs">The node runs.</param>
    /// <param name="page">The runs listed.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Their ids, or a failed read's error.</returns>
    public static async ValueTask<Result<IReadOnlySet<WorkflowRunId>>> Waiting(QuestionAsks? asks, IWorkflowRunStore runs, IEnumerable<WorkflowRun> page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(page);
        var waiting = new HashSet<WorkflowRunId>();
        if (asks is null)
        {
            return waiting;
        }

        foreach (var run in page.Where(static r => r.Status == WorkflowRunStatus.Running))
        {
            var rows = await runs.NodeRuns(run.Id, cancellationToken).ConfigureAwait(false);
            if (rows.IsError)
            {
                return rows.Error;
            }

            foreach (var row in rows.Value.Where(static r => r.Status == NodeRunStatus.Running))
            {
                var open = await asks.Open(new GraphAnswer(run.Id, row.NodeId, Text: null, Choice: null, By: string.Empty) { Item = row.ItemIndex > 0 ? row.ItemIndex : null }, cancellationToken).ConfigureAwait(false);
                if (open.IsError)
                {
                    return open.Error;
                }

                if (open.Value is not null)
                {
                    _ = waiting.Add(run.Id);
                    break;
                }
            }
        }

        return waiting;
    }

    /// <summary>The ledger key of a node's question or answer: the plain key for the first, ':q2' and on for those an agent asks after it.</summary>
    /// <param name="type">The event type.</param>
    /// <param name="answer">Names the run, node and item.</param>
    /// <param name="round">Which question, counted from 1.</param>
    /// <returns>The key.</returns>
    public static string RoundKey(string type, GraphAnswer answer, int round)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return RoundKey(Key(type, answer), round);
    }

    private static string RoundKey(string key, int round) => round <= 1 ? key : string.Create(CultureInfo.InvariantCulture, $"{key}:q{round}");

    /// <summary>The last question a node asked, answered or not.</summary>
    /// <param name="ledger">The ledger.</param>
    /// <param name="run">The run.</param>
    /// <param name="node">The node.</param>
    /// <param name="item">The loop item, or null.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The event and its number; (null, 0) when the node asked nothing.</returns>
    public static async ValueTask<Result<(LedgerEvent? Asked, int Round)>> Latest(ILedgerReader ledger, WorkflowRunId run, NodeId node, int? item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        var key = Key(EventTypes.WorkflowQuestion, run, node, item);
        LedgerEvent? last = null;
        var round = 0;
        while (true)
        {
            var next = await ledger.ByKey(RoundKey(key, round + 1), cancellationToken).ConfigureAwait(false);
            if (next.IsError)
            {
                return next.Error;
            }

            if (next.Value is null)
            {
                return (last, round);
            }

            (last, round) = (next.Value, round + 1);
        }
    }

    /// <summary>Why the question of version <paramref name="expected"/> takes no answer any more: it is answered (SND-HOME-017), or the node asks another one (SND-HOME-018). Null when it is still the one that is asked.</summary>
    /// <param name="answer">The answer about to be delivered.</param>
    /// <param name="expected">The version the person saw: the ledger sequence of the question.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The refusal, a failed read's error, or null.</returns>
    public async ValueTask<Error?> Moved(GraphAnswer answer, long expected, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var latest = await Latest(ledger, answer.Run, answer.Node, answer.Item, cancellationToken).ConfigureAwait(false);
        if (latest.IsError)
        {
            return latest.Error;
        }

        var (asked, round) = latest.Value;
        var answered = await ledger.ByKey(RoundKey(EventTypes.WorkflowAnswered, answer, Math.Max(round, 1)), cancellationToken).ConfigureAwait(false);
        if (answered.IsError)
        {
            return answered.Error;
        }

        if (answered.Value is not null)
        {
            return SindriErrors.HomeDecisionClosed.With($"'{answer.Node.Value}' of run {answer.Run.Value} is already answered; nothing was sent (fix: open the run to see the answer)");
        }

        return asked?.Sequence == expected
            ? null
            : SindriErrors.HomeAskSuperseded.With($"'{answer.Node.Value}' of run {answer.Run.Value} does not ask the question you saw any more; nothing was sent (fix: read the decision again)");
    }

    /// <summary>The workflow that waits for the answer: null for a node outside a loop (the run's own workflow), else the batch child the item's question recorded.</summary>
    /// <param name="answer">The answer.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The workflow's id or null, or SND-GRAPH-130 when the item asked nothing. An answered item keeps its workflow: only that workflow can say whether this is the answer it took (issue 5659).</returns>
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
            : SindriErrors.GraphNotWaiting.With($"'{answer.Node.Value}' asked nothing for item {item.ToString(CultureInfo.InvariantCulture)}");
    }

    // The batch workflow the item's 'workflow.question' names, or null when it asked nothing.
    private async ValueTask<Result<string?>> FromLedger(GraphAnswer answer, CancellationToken cancellationToken)
    {
        var asked = await ledger.ByKey(Key(EventTypes.WorkflowQuestion, answer), cancellationToken).ConfigureAwait(false);
        if (asked.IsError || asked.Value is null)
        {
            return asked.IsError ? asked.Error : (string?)null;
        }

        var payload = events.Payload<WorkflowQuestionPayload>(asked.Value);
        return payload.IsError ? payload.Error : payload.Value.BatchWorkflow;
    }
}
