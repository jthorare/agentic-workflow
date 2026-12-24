using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Boards.Definitions;

/// <summary>What a card goes through: the workflow that runs when a card enters a column.</summary>
/// <param name="Key">The stage's id.</param>
/// <param name="Title">The word the status line uses.</param>
/// <param name="Column">The column whose entry starts it.</param>
/// <param name="Workflow">The workflow's slug.</param>
/// <param name="Then">The column a successful run moves the card to.</param>
/// <param name="Needs">The values it needs from earlier stages.</param>
/// <param name="Gives">The values it gives.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BoardStage(
    [property: JsonPropertyName("id")] string Key,
    string Title,
    string Column,
    string Workflow,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Then = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Needs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Gives = null);
