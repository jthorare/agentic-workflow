namespace Aw.Sindri.Contracts.Workflows;

/// <summary>POST /sindri/workflows/{slug}/pause: the workflow is off.</summary>
/// <param name="Slug">The workflow.</param>
/// <param name="LatestRevision">Its newest revision, which stays saved.</param>
public sealed record WorkflowPaused(string Slug, int LatestRevision);
