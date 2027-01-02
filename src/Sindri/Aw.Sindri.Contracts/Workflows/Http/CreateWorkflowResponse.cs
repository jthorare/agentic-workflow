using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The new workflow, off, at revision 1.</summary>
/// <param name="Id">The workflow's id.</param>
/// <param name="Slug">Its slug.</param>
/// <param name="Revision">1.</param>
/// <param name="SpecHash">The revision's hash.</param>
public sealed record CreateWorkflowResponse(WorkflowId Id, WorkflowSlug Slug, int Revision, string SpecHash);
