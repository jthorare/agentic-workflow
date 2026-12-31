using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>What a re-run became.</summary>
/// <param name="Run">The new run's id.</param>
/// <param name="Status">'started', 'queued' or 'skipped' (one-per-workflow and another run is in flight; then both lists are empty and nothing was stored).</param>
/// <param name="Source">The run it was started from.</param>
/// <param name="Restored">The steps whose stored output the new run took from the source, in the graph's node order.</param>
/// <param name="Rerun">The steps the new run runs again: the chosen step and every step after it.</param>
public sealed record RerunWorkflowRunResponse(
    WorkflowRunId Run,
    string Status,
    WorkflowRunId Source,
    IReadOnlyList<string> Restored,
    IReadOnlyList<string> Rerun);
