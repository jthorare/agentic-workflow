using System.Text.Json.Nodes;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The body of POST /sindri/workflows/validate: a stored workflow (slug, and a revision or the newest) or a graph.</summary>
/// <param name="Slug">A stored workflow's slug, or null.</param>
/// <param name="Revision">Its revision, or null for the newest.</param>
/// <param name="Spec">A graph as a JSON object, or null.</param>
public sealed record ValidateWorkflowBody(string? Slug = null, int? Revision = null, JsonNode? Spec = null);
