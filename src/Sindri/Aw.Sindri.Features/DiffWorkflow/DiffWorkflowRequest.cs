using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.DiffWorkflow;

/// <summary>Read what changes from one saved revision of a workflow to another (GET /sindri/workflows/{slug}/diff, 'sindri wf diff', MCP workflow_diff).</summary>
/// <param name="Slug">The workflow.</param>
/// <param name="From">The revision before.</param>
/// <param name="To">The revision after.</param>
internal sealed record DiffWorkflowRequest(WorkflowSlug Slug, int From, int To) : IQuery<DiffWorkflowResponse>;
