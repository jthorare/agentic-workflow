using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.MarkWorkflowRunSeen;

/// <summary>The owner opened a run or dismissed its notes (POST /sindri/workflow-runs/{run}/seen): a failed run's Home row clears, and the run's notes leave Needs you.</summary>
/// <param name="Run">The run.</param>
internal sealed record MarkWorkflowRunSeenRequest(WorkflowRunId Run) : ICommand<MarkWorkflowRunSeenResponse>;
