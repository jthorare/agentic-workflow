using System.Text.Json.Serialization;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.Boards.Definitions;

/// <summary>What a card goes through: the workflow that runs when a card enters a column.</summary>
/// <param name="Key">The stage's id.</param>
/// <param name="Title">The word the status line uses.</param>
/// <param name="Column">The column whose entry starts it.</param>
/// <param name="Workflow">The workflow's slug.</param>
/// <param name="Then">The column a successful run moves the card to.</param>
/// <param name="Needs">The values it needs from earlier stages.</param>
/// <param name="Gives">The values it gives.</param>
/// <param name="Filter">The cards it runs for.</param>
/// <param name="Inputs">The map from workflow inputs to card values.</param>
/// <param name="Paused">Whether the board starts with it paused.</param>
public sealed record BoardStage(
    [property: JsonPropertyName("id")] string Key,
    string Title,
    string Column,
    string Workflow,
    string? Then = null,
    IReadOnlyList<string>? Needs = null,
    IReadOnlyList<string>? Gives = null,
    BoardBindingFilter? Filter = null,
    IReadOnlyDictionary<string, string>? Inputs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Paused = false);
