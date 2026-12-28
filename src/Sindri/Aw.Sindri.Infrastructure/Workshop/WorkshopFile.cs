using System.Text.Json.Serialization;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>'.agentic-workflow/workshop.json' as it is written. A field it doesn't know is refused: a person would approve steps without knowing it was left out.</summary>
/// <param name="Version">1.</param>
/// <param name="Steps">The steps.</param>
/// <param name="Schema">The '$schema' line of an editor.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record WorkshopFile(int Version, IReadOnlyList<WorkshopFileStep?> Steps, [property: JsonPropertyName("$schema")] string? Schema = null);
