using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.MarkWorkflowRunSeen;

/// <summary>What the mark did.</summary>
/// <param name="Run">The run.</param>
/// <param name="Marked">True when the run is a failed live run (now marked seen) or had notes on Needs you (now cleared); false when there was neither.</param>
internal sealed record MarkWorkflowRunSeenResponse(WorkflowRunId Run, bool Marked);
