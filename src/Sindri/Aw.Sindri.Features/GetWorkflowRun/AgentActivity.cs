using System.Text.Json.Serialization;

namespace Aw.Sindri.Features.GetWorkflowRun;

/// <summary>What a step's agent is doing, as its session's hooks last said.</summary>
/// <param name="Doing">One of Sindri's own sentences, never text from the session.</param>
/// <param name="Since">When it began, or null when the hooks keep no time for it.</param>
/// <param name="Agent">The agent's id, or null when the launch noted none.</param>
/// <param name="Worktree">The worktree the session works in, or null.</param>
internal sealed record AgentActivity(
    string Doing,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? Since = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Agent = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Worktree = null);
