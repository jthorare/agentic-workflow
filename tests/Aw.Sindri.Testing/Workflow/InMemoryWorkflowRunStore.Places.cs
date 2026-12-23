using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>The places of a 'queue' workflow's runs: the in-memory stand-in for the spec's 'maxRuns' and the ledger's open questions.</summary>
public sealed partial class InMemoryWorkflowRunStore
{
    /// <summary>Gets the workflows that set 'maxRuns', and the number each set.</summary>
    public IDictionary<WorkflowId, int> MaxRuns { get; } = new Dictionary<WorkflowId, int>();

    /// <summary>Gets each step's newest question: the session that asked it, and whether it has an answer.</summary>
    public IDictionary<RunStep, (string? Launch, bool Answered)> Questions { get; } = new Dictionary<RunStep, (string? Launch, bool Answered)>();

    /// <summary>Gets each step's agent session.</summary>
    public IDictionary<RunStep, string> Sessions { get; } = new Dictionary<RunStep, string>();

    private bool Full(WorkflowId workflow, List<WorkflowRun> counted) =>
        MaxRuns.TryGetValue(workflow, out var max) ? counted.Where(r => !Stopped(r.Id)).Take(max).Count() >= max : counted.Count > 0;

    // Whether every step of the run that has not ended waits for a person.
    private bool Stopped(WorkflowRunId run)
    {
        var going = _nodeRuns.Values.Where(n => n.RunId == run && n.Status is NodeRunStatus.Running or NodeRunStatus.Waiting)
            .Select(static n => new RunStep(n.RunId, n.NodeId, n.ItemIndex)).ToList();
        return going.Count > 0 && going.TrueForAll(step =>
            Questions.TryGetValue(step, out var asked) && !asked.Answered
            && (asked.Launch is null || !Sessions.TryGetValue(step, out var session) || string.Equals(session, asked.Launch, StringComparison.Ordinal)));
    }
}
