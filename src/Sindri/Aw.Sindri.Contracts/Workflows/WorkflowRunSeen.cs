namespace Aw.Sindri.Contracts.Workflows;

/// <summary>POST /sindri/workflow-runs/{run}/seen: what the mark did.</summary>
/// <param name="Run">The run.</param>
/// <param name="Marked">True when the run was a failed live run (now seen) or had notes on Needs you (now cleared); false when there was nothing to mark.</param>
public sealed record WorkflowRunSeen(string Run, bool Marked);
