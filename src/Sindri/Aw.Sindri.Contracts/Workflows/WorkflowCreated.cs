namespace Aw.Sindri.Contracts.Workflows;

/// <summary>POST /sindri/workflows: the new workflow, off, at its first revision.</summary>
/// <param name="Id">The workflow's id.</param>
/// <param name="Slug">The workflow.</param>
/// <param name="Revision">Its first revision.</param>
/// <param name="SpecHash">The hash of its graph.</param>
public sealed record WorkflowCreated(string Id, string Slug, int Revision, string SpecHash);
