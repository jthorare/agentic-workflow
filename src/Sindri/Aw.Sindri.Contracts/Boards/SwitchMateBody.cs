using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Boards;

/// <summary>POST /sindri/mate/switch: another agent or model goes on as the Mate (issue 5696).</summary>
/// <param name="Provider">The wire id of the agent, such as 'antigravity', 'claude-code' or 'codex'; null keeps the agent or takes the next one.</param>
/// <param name="Model">A model of that agent, or null for its default.</param>
/// <param name="Effort">How hard it thinks, or null for the default.</param>
public sealed record SwitchMateBody(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Provider = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Model = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Effort = null);
