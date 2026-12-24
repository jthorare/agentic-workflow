using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Boards.Definitions;

/// <summary>A workflow of the board that no column starts: a trigger of its own, or another workflow, runs it.</summary>
/// <param name="Key">The event's id.</param>
/// <param name="Workflow">The workflow's slug.</param>
/// <param name="Paused">Whether the board starts with it paused.</param>
public sealed record BoardEvent([property: JsonPropertyName("id")] string Key, string Workflow,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Paused = false);
