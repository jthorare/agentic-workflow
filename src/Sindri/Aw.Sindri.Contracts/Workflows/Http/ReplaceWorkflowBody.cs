using System.Text.Json.Nodes;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The body of PUT /sindri/workflows/{slug}.</summary>
/// <param name="BaseRevision">The latest revision the caller read.</param>
/// <param name="Spec">The whole graph as a JSON object.</param>
public sealed record ReplaceWorkflowBody(int? BaseRevision = null, JsonNode? Spec = null);
