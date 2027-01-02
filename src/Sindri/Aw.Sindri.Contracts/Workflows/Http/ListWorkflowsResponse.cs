namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The workflows, by slug.</summary>
/// <param name="Workflows">One row per workflow; none when nothing was made yet.</param>
public sealed record ListWorkflowsResponse(IReadOnlyList<WorkflowSummary> Workflows);
