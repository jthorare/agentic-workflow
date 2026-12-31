using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>A workflow that a column offers to the card's agent.</summary>
/// <param name="Slug">The name to call it by.</param>
/// <param name="Purpose">What it is for, or its name when it has no description.</param>
/// <param name="Inputs">What it takes.</param>
public sealed record ColumnWorkflow(WorkflowSlug Slug, string Purpose, IReadOnlyList<ColumnWorkflowInput> Inputs);
