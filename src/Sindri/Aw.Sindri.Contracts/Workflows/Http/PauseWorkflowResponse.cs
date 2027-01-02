using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The workflow is off.</summary>
/// <param name="Slug">The workflow.</param>
/// <param name="LatestRevision">Its newest revision, which stays saved.</param>
public sealed record PauseWorkflowResponse(WorkflowSlug Slug, int LatestRevision);
