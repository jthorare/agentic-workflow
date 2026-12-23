using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>The places of a 'queue' workflow's runs: the in-memory stand-in for the spec's 'maxRuns' and the ledger's open questions.</summary>
public sealed partial class InMemoryWorkflowRunStore
{
    /// <summary>Gets the workflows that set 'maxRuns', and the number each set.</summary>
    public Dictionary<WorkflowId, int> MaxRuns { get; } = [];

    /// <summary>Gets the runs that wait for a person's answer.</summary>
    public HashSet<WorkflowRunId> Asking { get; } = [];

    private bool Full(WorkflowId workflow, List<WorkflowRun> counted) =>
        MaxRuns.TryGetValue(workflow, out var max) ? counted.Count(r => !Asking.Contains(r.Id)) >= max : counted.Count > 0;
}
