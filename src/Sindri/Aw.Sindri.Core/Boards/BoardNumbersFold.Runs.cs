using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Core.Boards;

/// <summary>The run events: which run works for which card, and what a person did to it. Test runs are left out.</summary>
public sealed partial class BoardNumbersFold
{
    private const string CancelCommand = "CancelWorkflowRun";

    // why: cancelling a running run is recorded twice, neither naming the other: the person's command (no run) and the run's end (no person). The two are paired when this close.
    private static readonly TimeSpan _cancelWindow = TimeSpan.FromMinutes(2);

    private readonly Dictionary<WorkflowRunId, BoardNumbersRun> _runs = [];
    private readonly List<DateTimeOffset> _cancelCommands = [];
    private readonly List<(WorkflowRunId Run, DateTimeOffset At)> _cancelledRuns = [];
    private readonly List<DateTimeOffset> _cancelledByPerson = [];
    private int _continuedBySindri;
    private bool _continuedRecorded;

    private static void RunFolds(Dictionary<string, Func<BoardNumbersFold, LedgerEvent, Error?>> folds)
    {
        folds[EventTypes.WorkflowRunStarted] = static (f, e) => f.Read<WorkflowRunStartedPayload>(e, p => f.Started(p, e));
        folds[EventTypes.WorkflowRunFinished] = static (f, e) => f.Read<WorkflowRunFinishedPayload>(e, p => f.CloseRun(p.RunId, e.Envelope.OccurredAt));
        folds[EventTypes.WorkflowRunCancelled] = static (f, e) => f.Read<WorkflowRunCancelledPayload>(e, p => f.Cancelled(p, e));
        folds[EventTypes.CommandHandled] = static (f, e) => f.Read<CommandHandled>(e, p => f.Commanded(p, e));
        folds[BoardRunContinued.Type] = static (f, e) => f.Read<BoardRunContinued>(e, p => f.Continued(p, e));
    }

    private BoardNumbersCard? CardOf(WorkflowRunId run) => _runs.TryGetValue(run, out var known) ? known.Card : null;

    private void Linked(BoardNumbersCard card, BoardCardLinked link)
    {
        if (link.Kind == BoardCardLinkKind.Pr)
        {
            Bound(card, link.Reference);
        }
        else if (link.Kind == BoardCardLinkKind.Run && WorkflowRunId.TryFrom(link.Reference, out var run))
        {
            _ = _runs.TryAdd(run, new BoardNumbersRun(card));
        }
    }

    private void Started(WorkflowRunStartedPayload started, LedgerEvent recorded)
    {
        var id = CardBoundRun.CardOf(started.Trigger) ?? BoardRunOrigin.Card(started.Trigger);
        if (string.Equals(started.Mode, WorkflowRunMode.Test, StringComparison.Ordinal) || id is not { } card || !_cards.TryGetValue(card, out var state))
        {
            return;
        }

        _runs[started.RunId] = new BoardNumbersRun(state);
        var at = recorded.Envelope.OccurredAt;
        Touch(state, at);

        // why: a 'wf rerun' is always a run again; a 'wf run' by hand is one when the workflow already ran for the card
        var again = !state.Workflows.Add(started.WorkflowId.Value);
        var (kind, by) = Origin(started.Trigger);
        if (string.Equals(kind, WorkflowRunNumbers.Rerun, StringComparison.Ordinal) || (again && string.Equals(kind, WorkflowRunNumbers.Manual, StringComparison.Ordinal)))
        {
            Rescue(state, BoardRescue.StartedAgain, by, at);
        }
    }

    private static (string Kind, string By) Origin(string trigger)
    {
        try
        {
            var parsed = System.Text.Json.Nodes.JsonNode.Parse(trigger) as System.Text.Json.Nodes.JsonObject;
            return (Text(parsed, "kind"), Text(parsed, "by"));
        }
        catch (System.Text.Json.JsonException)   // boundary: a trigger the redactor cut is not JSON and names nobody
        {
            return (string.Empty, string.Empty);
        }

        static string Text(System.Text.Json.Nodes.JsonObject? holder, string field) =>
            holder?[field] is System.Text.Json.Nodes.JsonValue value && value.TryGetValue<string>(out var text) ? text : string.Empty;
    }

    // a queued run is cancelled by the caller, whose name is on the event
    private void Cancelled(WorkflowRunCancelledPayload cancelled, LedgerEvent recorded)
    {
        var at = recorded.Envelope.OccurredAt;
        CloseRun(cancelled.RunId, at);
        if (ByPerson(cancelled.By))
        {
            _cancelledByPerson.Add(at);
            if (CardOf(cancelled.RunId) is { } card)
            {
                Rescue(card, BoardRescue.Cancelled, cancelled.By, at);
            }
        }
        else
        {
            _cancelledRuns.Add((cancelled.RunId, at));
        }
    }

    private void Commanded(CommandHandled handled, LedgerEvent recorded)
    {
        if (string.Equals(handled.Command.Value, CancelCommand, StringComparison.Ordinal) && handled.Outcome == Commands.CommandOutcome.Accepted && ByPerson(handled.Caller))
        {
            _cancelCommands.Add(recorded.Envelope.OccurredAt);
        }
    }

    // a queued cancel names its person, so it uses up its own command. Each command left cancels the one run that ended closest to it; one given before the last such run had ended
    // asked for that run again and takes no other. A run of another board takes its command away, so it isn't laid on this board.
    private void PairCancels()
    {
        foreach (var at in _cancelledByPerson)
        {
            if (Closest(_cancelCommands, static c => c, at) is { } own)
            {
                _cancelCommands.RemoveAt(own);
            }
        }

        var ended = DateTimeOffset.MinValue;
        foreach (var command in _cancelCommands)
        {
            if (command < ended || Closest(_cancelledRuns, static r => r.At, command) is not { } best)
            {
                continue;
            }

            var (run, at) = _cancelledRuns[best];
            ended = at;
            if (CardOf(run) is { } card)
            {
                Rescue(card, BoardRescue.Cancelled, Person, at);
            }

            _cancelledRuns.RemoveAt(best);
        }
    }

    private static int? Closest<T>(List<T> items, Func<T, DateTimeOffset> at, DateTimeOffset to)
    {
        int? best = null;
        for (var i = 0; i < items.Count; i++)
        {
            if ((at(items[i]) - to).Duration() <= (best is { } held ? (at(items[held]) - to).Duration() : _cancelWindow))
            {
                best = i;
            }
        }

        return best;
    }

    private void Continued(BoardRunContinued continued, LedgerEvent recorded)
    {
        _continuedRecorded = true;
        if (!_runs.TryGetValue(continued.RunId, out var run))
        {
            return;
        }

        run.Continued = true;
        if (string.Equals(continued.By, "person", StringComparison.Ordinal))
        {
            Rescue(run.Card, BoardRescue.StartedAgain, Person, recorded.Envelope.OccurredAt);
        }
        else if (Inside(recorded.Envelope.OccurredAt))
        {
            _continuedBySindri++;
        }
    }

    private sealed class BoardNumbersRun(BoardNumbersCard card)
    {
        public BoardNumbersCard Card { get; } = card;

        public bool Continued { get; set; }
    }
}
