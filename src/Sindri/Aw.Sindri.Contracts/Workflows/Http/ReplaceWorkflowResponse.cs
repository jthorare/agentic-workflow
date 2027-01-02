using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The revision the replace made.</summary>
/// <param name="Slug">The workflow.</param>
/// <param name="Revision">The new revision.</param>
/// <param name="SpecHash">Its hash.</param>
public sealed record ReplaceWorkflowResponse(WorkflowSlug Slug, int Revision, string SpecHash);
