using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Boards.Definitions;

/// <summary>A column binding that is not a stage: on leaving a column, on an action, or with a filter or inputs.</summary>
/// <param name="Column">The column.</param>
/// <param name="On">'enter', 'exit' or 'action'.</param>
/// <param name="Workflow">The workflow's slug.</param>
/// <param name="Action">The action's name, for 'action'.</param>
/// <param name="Then">The column a successful run moves the card to.</param>
/// <param name="Inputs">The map from workflow inputs to card values.</param>
/// <param name="Filter">The cards it runs for.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BoardDefinitionBinding(
    string Column,
    string On,
    string Workflow,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Action = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Then = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, string>? Inputs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonObject? Filter = null);
