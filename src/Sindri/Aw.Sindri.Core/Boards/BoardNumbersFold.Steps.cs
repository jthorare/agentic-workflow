using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Core.Boards;

/// <summary>The step and question events: what ran again, and how long something waited.</summary>
public sealed partial class BoardNumbersFold
{
    // why: the words the engine writes while a step waits for a free slot ('launch slot (waiting)', 'launch slot (3 ahead)')
    private const string SlotWait = "launch slot";

    private readonly HashSet<(BoardNumbersCard Card, string Workflow, NodeId Node, int Item)> _ran = [];
    private readonly Dictionary<(string Workflow, string Step), int> _repeated = [];
    private readonly Dictionary<BoardNumbersStep, DateTimeOffset> _asked = [];
    private readonly Dictionary<BoardNumbersStep, DateTimeOffset> _slot = [];
    private readonly List<TimeSpan> _forPerson = [];
    private readonly List<TimeSpan> _forMachine = [];
    private int _repeatedRuns;
    private int _afterRestart;

    private static void StepFolds(Dictionary<string, Func<BoardNumbersFold, LedgerEvent, Error?>> folds)
    {
        folds[EventTypes.WorkflowNodeStarted] = static (f, e) => f.Read<WorkflowNodeStartedPayload>(e, p => f.Ran(new BoardNumbersStep(p.RunId, p.NodeId, p.ItemIndex), e));
        folds[EventTypes.WorkflowNodeFinished] = static (f, e) => f.Read<WorkflowNodeFinishedPayload>(e, p => f.Ended(new BoardNumbersStep(p.RunId, p.NodeId, p.ItemIndex), e.Envelope.OccurredAt));
        folds[EventTypes.WorkflowNodeFailed] = static (f, e) => f.Read<WorkflowNodeFailedPayload>(e, p => f.Ended(new BoardNumbersStep(p.RunId, p.NodeId, p.ItemIndex), e.Envelope.OccurredAt));
        folds[EventTypes.WorkflowNodeAgentChanged] = static (f, e) => f.Read<WorkflowNodeAgentChangedPayload>(e, p => f.AgentChanged(new BoardNumbersStep(p.RunId, p.NodeId, p.ItemIndex), p.WaitingOn, e.Envelope.OccurredAt));
        folds[EventTypes.WorkflowNodeTakenOver] = static (f, e) => f.Read<WorkflowNodeTakenOverPayload>(e, p =>
        {
            if (f.CardOf(p.RunId) is { } card)
            {
                f.Rescue(card, BoardRescue.TakenOver, p.By, e.Envelope.OccurredAt);
            }
        });
        folds[EventTypes.WorkflowQuestion] = static (f, e) => f.Read<WorkflowQuestionPayload>(e, p =>
        {
            if (f.CardOf(p.Run) is not null)
            {
                _ = f._asked.TryAdd(new BoardNumbersStep(p.Run, p.Node, p.Item ?? 0), e.Envelope.OccurredAt);
            }
        });
        folds[EventTypes.WorkflowAnswered] = static (f, e) => f.Read<WorkflowAnsweredPayload>(e, p => f.Close(f._asked, f._forPerson, new BoardNumbersStep(p.Run, p.Node, p.Item ?? 0), e.Envelope.OccurredAt));
    }

    private void Ran(BoardNumbersStep step, LedgerEvent recorded)
    {
        if (!_runs.TryGetValue(step.Run, out var run))
        {
            return;
        }

        var at = recorded.Envelope.OccurredAt;
        var workflow = step.Run.Value.Split('@')[0];
        Touch(run.Card, at);
        if (_ran.Add((run.Card, workflow, step.Node, step.Item)) || !Inside(at))
        {
            return;
        }

        if (run.Continued)
        {
            _afterRestart++;
            return;
        }

        _repeatedRuns++;
        var key = (workflow, step.Node.Value);
        _repeated[key] = _repeated.GetValueOrDefault(key) + 1;
    }

    private void AgentChanged(BoardNumbersStep step, string? waitingOn, DateTimeOffset at)
    {
        if (CardOf(step.Run) is null)
        {
            return;
        }

        if (waitingOn?.StartsWith(SlotWait, StringComparison.Ordinal) == true)
        {
            _ = _slot.TryAdd(step, at);
        }
        else
        {
            Close(_slot, _forMachine, step, at);
        }
    }

    private void Ended(BoardNumbersStep step, DateTimeOffset at)
    {
        // why: the events of a step don't agree on the item index of a step outside a loop (0 or 1), so both are closed
        Close(_slot, _forMachine, step, at);
        Close(_asked, _forPerson, step, at);
    }

    // a wait counts when it was still open inside the period, with its whole length
    private void Close(Dictionary<BoardNumbersStep, DateTimeOffset> open, List<TimeSpan> closed, BoardNumbersStep step, DateTimeOffset at)
    {
        if (open.Remove(step, out var from) && at >= _since)
        {
            closed.Add(at - from);
        }
    }

    private void CloseRun(WorkflowRunId run, DateTimeOffset at)
    {
        foreach (var step in _asked.Keys.Where(s => s.Run == run).ToList())
        {
            Close(_asked, _forPerson, step, at);
        }

        foreach (var step in _slot.Keys.Where(s => s.Run == run).ToList())
        {
            Close(_slot, _forMachine, step, at);
        }
    }

    private readonly record struct BoardNumbersStep(WorkflowRunId Run, NodeId Node, int Item);
}
