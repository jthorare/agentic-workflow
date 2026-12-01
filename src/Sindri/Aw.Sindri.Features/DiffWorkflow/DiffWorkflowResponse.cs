using Aw.Sindri.Core.Graph.Diff;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.DiffWorkflow;

/// <summary>What changes from revision <paramref name="From"/> to revision <paramref name="To"/>.</summary>
/// <param name="Slug">The workflow.</param>
/// <param name="From">The revision before.</param>
/// <param name="To">The revision after.</param>
/// <param name="Diff">The steps added, removed and changed, and the edges added and removed.</param>
internal sealed record DiffWorkflowResponse(WorkflowSlug Slug, int From, int To, WorkflowRevisionDiff Diff);
