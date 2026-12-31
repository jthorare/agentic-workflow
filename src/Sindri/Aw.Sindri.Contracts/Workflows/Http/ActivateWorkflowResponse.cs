using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The workflow is on.</summary>
/// <param name="Slug">The workflow.</param>
/// <param name="Revision">The revision its triggers run.</param>
/// <param name="SpecHash">That revision's hash.</param>
public sealed record ActivateWorkflowResponse(WorkflowSlug Slug, int Revision, string SpecHash);
