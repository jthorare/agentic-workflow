using System.Text.Json.Serialization;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.Boards.Definitions;

/// <summary>A column binding that is not a stage: on leaving a column, on an action, or with a filter or inputs.</summary>
/// <param name="Column">The column.</param>
/// <param name="On">'enter', 'exit' or 'action'.</param>
/// <param name="Workflow">The workflow's slug.</param>
/// <param name="Action">The action's name, for 'action'.</param>
/// <param name="Then">The column a successful run moves the card to.</param>
/// <param name="Inputs">The map from workflow inputs to card values.</param>
/// <param name="Filter">The cards it runs for.</param>
/// <param name="Paused">Whether the board starts with it paused.</param>
public sealed record BoardDefinitionBinding(
    string Column,
    string On,
    string Workflow,
    string? Action = null,
    string? Then = null,
    IReadOnlyDictionary<string, string>? Inputs = null,
    BoardBindingFilter? Filter = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Paused = false);
