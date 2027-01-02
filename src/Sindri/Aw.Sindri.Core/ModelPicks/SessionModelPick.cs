using System.Text.Json.Serialization;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.ModelPicks;

/// <summary>What a person may pick for a session Sindri started, and what waits for its next turn (issue 5696).</summary>
/// <param name="Model">The model the session was started with, or null for the agent's default.</param>
/// <param name="Pending">The agent and model that take over once the turn ends, or null.</param>
/// <param name="LockedBy">Why nothing can be picked now, or null.</param>
public sealed record SessionModelPick(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Model = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SwitchPick? Pending = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LockedBy = null);
