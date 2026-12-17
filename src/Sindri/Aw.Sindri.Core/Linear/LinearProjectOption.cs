using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Linear;

/// <summary>A project in the workspace's lookups. Two projects may share a name; their ids and teams tell them apart.</summary>
/// <param name="Uuid">Linear's id.</param>
/// <param name="Name">The project's name.</param>
/// <param name="TeamUuids">The Linear ids of every team it belongs to, teams Sindri doesn't read included.</param>
/// <param name="LeadUuid">The lead's Linear user id, or null.</param>
/// <param name="State">backlog, planned, started, paused, completed or canceled; empty when Linear sent none.</param>
public sealed record LinearProjectOption(
    [property: JsonPropertyName("id")] string Uuid,
    string Name,
    [property: JsonPropertyName("teamIds")] IReadOnlyList<string> TeamUuids,
    [property: JsonPropertyName("leadId")] string? LeadUuid,
    string State);
