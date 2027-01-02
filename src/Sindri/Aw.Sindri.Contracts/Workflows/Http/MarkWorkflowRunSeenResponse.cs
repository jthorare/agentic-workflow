using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>What the mark did.</summary>
/// <param name="Run">The run.</param>
/// <param name="Marked">True when the run is a failed live run (now marked seen) or had notes on Needs you (now cleared); false when there was neither.</param>
public sealed record MarkWorkflowRunSeenResponse(WorkflowRunId Run, bool Marked);
