using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Graphs;

/// <summary>
/// The parking blocks (issue 2258, PR 9). A 'wait' node sleeps on a Temporal timer, an 'ask_owner' node waits for the 'Answer' update or its timeout; neither polls.
/// Both park after their block has answered, while the node is still 'running', so a cancel (which cancels the timer or the wait) ends the node 'cancelled'.
/// </summary>
internal sealed partial class GraphWorkflow
{
    private readonly Dictionary<string, GraphAnswerInput> _answers = new(StringComparer.Ordinal);
    private string? _asking;
    private IReadOnlyList<string> _choices = [];
    private bool _freeText;

    /// <summary>
    /// Takes the answer to the 'ask_owner' node now waiting. A node whose question is posted but whose wait has not started yet (the block activity is still returning) gets a short bounded wait first,
    /// so an agent that saw the question can answer it at once.
    /// </summary>
    /// <param name="input">The answer.</param>
    /// <returns>Who answered.</returns>
    [WorkflowUpdate("Answer")]
    public async Task<string> AnswerAsync(GraphAnswerInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!string.Equals(_asking, input.Node, StringComparison.Ordinal))
        {
            var reached = await Workflow.WaitConditionAsync(() => string.Equals(_asking, input.Node, StringComparison.Ordinal), _askingGrace).ConfigureAwait(true);
            if (!reached)
            {
                throw NotReached(input.Node);
            }
        }

        Refuse(input);   // why: the state may have moved while the update waited
        _answers[input.Node] = input;
        return input.By;
    }

    /// <summary>Refuses an answer when no question waits or can soon wait at that node, it was answered already, or (once the node is waiting) the answer is not one it takes.</summary>
    /// <param name="input">The answer.</param>
    [WorkflowUpdateValidator(nameof(AnswerAsync))]
    public void CheckAnswer(GraphAnswerInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var starting = _current is { } current && string.Equals(current.Type, "ask_owner", StringComparison.Ordinal) && string.Equals(current.Id.Value, input.Node, StringComparison.Ordinal);
        if (!starting && !string.Equals(_asking, input.Node, StringComparison.Ordinal))
        {
            throw NotWaiting(input.Node);
        }

        Refuse(input, requireAsking: false);
    }

    /// <summary>The answer the run took at a node, also after the run ended; null when it took none. It tells a lost reply from a lost answer (issue 5659).</summary>
    /// <param name="node">The 'ask_owner' node.</param>
    /// <param name="item">Always 0 here: a loop's item is asked at its batch's workflow.</param>
    /// <returns>The answer as it was given, or null.</returns>
    [WorkflowQuery("taken-answer")]
    public GraphAnswerInput? TakenAnswer(string node, int item) => item == 0 ? _answers.GetValueOrDefault(node) : null;

    private static readonly TimeSpan _askingGrace = TimeSpan.FromSeconds(5);

    // why: the grace ran out before the node posted its question, so the answer is early, not late; the text says to retry
    private static ApplicationFailureException NotReached(string node) => new($"'{node}' is not waiting for an answer yet: the run has not reached that question. Retry in a few seconds", errorType: AnswerRefusal.NotWaiting, nonRetryable: true);

    private static ApplicationFailureException NotWaiting(string node) => new($"'{node}' is not waiting for an answer", errorType: AnswerRefusal.NotWaiting, nonRetryable: true);

    // why: the choices are known only once the node waits, so a node that has not started waiting yet is checked again by the handler
    private void Refuse(GraphAnswerInput input, bool requireAsking = true)
    {
        var waiting = string.Equals(_asking, input.Node, StringComparison.Ordinal);
        if (_answers.ContainsKey(input.Node) || (requireAsking && !waiting))
        {
            throw NotWaiting(input.Node);
        }

        if (waiting && AskOwnerBlock.CheckAnswer(_choices, input.Text, input.Choice, _freeText) is { } problem)
        {
            throw new ApplicationFailureException(problem, errorType: AnswerRefusal.BadAnswer, nonRetryable: true);
        }
    }

    // why: the node's block ran as an activity and succeeded; what is left is the waiting, which only the workflow may do
    private async Task<GraphBlockOutcome> Park(GraphSpec spec, GraphNode node, GraphBlockOutcome outcome)
    {
        if (outcome.Status != NodeRunStatus.Succeeded || outcome.Fenced)
        {
            return outcome;   // why: a test run's block activity already answered the wait or the question (GraphTestWalk), so nothing parks
        }

        return node.Type switch
        {
            "wait" => await Sleep(outcome).ConfigureAwait(true),
            // @removeAfter 2027-03-31: Older walks omit the schedule_once timer.
            "schedule_once" when Workflow.Patched("graph-schedule-once-1") => await Sleep(outcome).ConfigureAwait(true),   // why: a run that started before this block existed replays without the timer
            "ask_owner" => await Ask(node, outcome).ConfigureAwait(true),
            // @removeAfter 2027-03-31: Older walks omit the PR polling timer.
            PrWaitBlock.TypeName when Workflow.Patched("graph-pr-wait-1") => await PrWait(outcome, () => RunBlock(spec, node)).ConfigureAwait(true),
            BoardCardWakeBlock.TypeName => await CardWake(outcome, () => RunBlock(spec, node)).ConfigureAwait(true),
            _ => outcome,
        };
    }

    // why: the sleep is the block's own 'waitedSeconds' (wakeAt minus the block's clock), never wakeAt minus Workflow.UtcNow: the block and
    // the Temporal server keep separate clocks, so comparing them can end a wait at once (it did: the parking tests' fake clock sat months
    // behind the server and every wait node finished before anyone saw it running)
    internal static async Task<GraphBlockOutcome> Sleep(GraphBlockOutcome outcome)
    {
        var seconds = JsonNode.Parse(outcome.Output ?? "{}")?["waitedSeconds"] is JsonValue v && v.TryGetValue<double>(out var wait) ? wait : 0;
        if (seconds > 0)
        {
            await Workflow.DelayAsync(TimeSpan.FromSeconds(seconds)).ConfigureAwait(true);
        }

        return outcome;
    }

    private async Task<GraphBlockOutcome> Ask(GraphNode node, GraphBlockOutcome outcome)
    {
        var config = JsonNode.Parse(outcome.Input ?? "{}") as JsonObject ?? [];
        var id = node.Id.Value;
        _asking = id;
        _choices = AskOwnerBlock.ChoicesOf(config);
        _freeText = AskOwnerBlock.FreeTextOf(config);
        try
        {
            if (AskOwnerBlock.TimeoutOf(config) is { } limit)
            {
                _ = await Workflow.WaitConditionAsync(() => _answers.ContainsKey(id), limit).ConfigureAwait(true);
            }
            else
            {
                await Workflow.WaitConditionAsync(() => _answers.ContainsKey(id)).ConfigureAwait(true);
            }
        }
        finally
        {
            _asking = null;
        }

        // why: an answer that arrived as the timer fired still wins; the update handler ran, so the map has it
        var resolved = _answers.TryGetValue(id, out var given)
            ? AskOwnerBlock.Resolve(config, given.Text ?? given.Choice, given.By, given.Note)
            : AskOwnerBlock.Resolve(config, answer: null, answeredBy: "timeout");
        return outcome with { Output = resolved.OutputJson(), Taken = [resolved.Branch] };
    }

    /// <summary>
    /// Parks a 'pr_wait' node (#5511 PR 1). The block answered once; while its answer says the wait is not over, the workflow sleeps on a Temporal timer, runs the block again, and gives up at the
    /// node's 'timeoutSeconds' with timedOut: true (the node still succeeds: the caller branches on 'met'). A block that fails on a re-read ends the wait with that failure.
    /// The deadline reads Workflow.UtcNow only, so replay is deterministic.
    /// </summary>
    /// <param name="first">What the block answered the first time.</param>
    /// <param name="reread">Runs the block again.</param>
    /// <returns>The last answer.</returns>
    internal static async Task<GraphBlockOutcome> PrWait(GraphBlockOutcome first, Func<Task<GraphBlockOutcome>> reread)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(reread);
        var config = JsonNode.Parse(first.Input ?? "{}") as JsonObject ?? [];
        var last = await Reread(first, reread, PrWaitBlock.IntervalOf(config), PrWaitBlock.TimeoutOf(config), Met).ConfigureAwait(true);
        return last.Status != NodeRunStatus.Succeeded || Met(last) ? last : last with { Output = Mark(last.Output, "timedOut") };
    }

    /// <summary>
    /// Parks a 'board_card_wake' node (issue 5979) while its answer says to ask again: the card's agent only reads now, or its run is busy, and no second event comes for the commit.
    /// After <see cref="BoardCardWakeBlock.AskForSeconds"/> the last answer stands, so the node leaves by 'skip'.
    /// </summary>
    /// <param name="first">What the block answered the first time.</param>
    /// <param name="reread">Runs the block again.</param>
    /// <returns>The last answer.</returns>
    internal static Task<GraphBlockOutcome> CardWake(GraphBlockOutcome first, Func<Task<GraphBlockOutcome>> reread) =>
        Reread(first, reread, TimeSpan.FromSeconds(BoardCardWakeBlock.AskEverySeconds), TimeSpan.FromSeconds(BoardCardWakeBlock.AskForSeconds), static o => !Says(o, BoardCardWakeBlock.AskAgainField));

    // Runs the block again on a timer until its answer is done or the limit passes; five failed runs in a row are the answer too.
    private static async Task<GraphBlockOutcome> Reread(GraphBlockOutcome first, Func<Task<GraphBlockOutcome>> reread, TimeSpan interval, TimeSpan limit, Func<GraphBlockOutcome, bool> done)
    {
        var deadline = Workflow.UtcNow + limit;
        var (outcome, failures) = (first, 0);
        while (!done(outcome))
        {
            var left = deadline - Workflow.UtcNow;
            if (left <= TimeSpan.Zero)
            {
                return outcome;
            }

            await Workflow.DelayAsync(left < interval ? left : interval).ConfigureAwait(true);
            var next = await reread().ConfigureAwait(true);
            if (next.Status != NodeRunStatus.Succeeded)
            {
                // why: the block activity gets one attempt, so one forge hiccup hours into a wait must not fail the node; five in a row do
                if (++failures >= MaxReadFailures)
                {
                    return next;
                }

                continue;
            }

            (outcome, failures) = (next, 0);
        }

        return outcome;
    }

    private const int MaxReadFailures = 5;

    private static bool Met(GraphBlockOutcome outcome) => Says(outcome, "met");

    private static bool Says(GraphBlockOutcome outcome, string flag) => JsonNode.Parse(outcome.Output ?? "{}")?[flag] is JsonValue v && v.TryGetValue<bool>(out var on) && on;

    private static string? Mark(string? output, string flag)
    {
        var node = JsonNode.Parse(output ?? "{}") as JsonObject ?? [];
        node[flag] = true;
        return node.ToJsonString();
    }
}
