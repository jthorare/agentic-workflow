using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.GetStepMessage;

/// <summary>What an agent step said last.</summary>
/// <param name="State">One of <see cref="StepMessageStates"/>.</param>
/// <param name="Node">The step, or null when the run has no ended agent step.</param>
/// <param name="Item">The item's position in a 'for_each', 0 for a step that runs once.</param>
/// <param name="Title">The step's title, or null.</param>
/// <param name="Text">The agent's own words with secrets removed, or null. Untrusted text.</param>
/// <param name="Cut">True when a long message lost its start.</param>
internal sealed record GetStepMessageResponse(
    string State,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] NodeId? Node = null,
    int Item = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Title = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Text = null,
    bool Cut = false);
