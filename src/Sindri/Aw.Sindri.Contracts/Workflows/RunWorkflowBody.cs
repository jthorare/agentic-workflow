using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Workflows;

/// <summary>The body of POST /sindri/workflows/{slug}/runs. The field is always written (Sindri binds required constructor parameters), as null when the run hands on nothing.</summary>
/// <param name="Payload">What the manual trigger hands on, as JSON text of an object, or null for none.</param>
/// <param name="Revision">An explicit revision, omitted to run the current revision.</param>
public sealed record RunWorkflowBody(
    string? Payload,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Revision = null);
