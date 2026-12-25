using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Linear;

/// <summary>An initiative in the workspace's lookups. Its projects may belong to several teams.</summary>
/// <param name="Uuid">Linear's id.</param>
/// <param name="Name">The initiative's name.</param>
/// <param name="OwnerUuid">The owner's Linear user id, or null.</param>
/// <param name="ProjectUuids">The Linear ids of its own projects; a child initiative lists its projects itself.</param>
public sealed record LinearInitiativeOption(
    [property: JsonPropertyName("id")] string Uuid,
    string Name,
    [property: JsonPropertyName("ownerId")] string? OwnerUuid,
    [property: JsonPropertyName("projectIds")] IReadOnlyList<string> ProjectUuids);
