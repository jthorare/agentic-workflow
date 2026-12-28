using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.GetStepMessage;

/// <summary>The last message of a run's agent step (GET /sindri/workflow-runs/{run}/last-message; issue 6762).</summary>
/// <param name="Run">The run.</param>
/// <param name="Node">The step, or null for the agent step that ended last.</param>
/// <param name="Item">The item's position in a 'for_each', 0 for a step that runs once; read only with <paramref name="Node"/>.</param>
internal sealed record GetStepMessageRequest(WorkflowRunId Run, NodeId? Node = null, int Item = 0) : IQuery<GetStepMessageResponse>;
