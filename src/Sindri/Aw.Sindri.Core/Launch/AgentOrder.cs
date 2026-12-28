namespace Aw.Sindri.Core.Launch;

/// <summary>The one order in which Sindri takes an agent when nobody named one (owner decision, 2026-12-23): Antigravity, then Claude Code, then Codex. Cursor isn't in it: it runs only when it is named.</summary>
public static class AgentOrder
{
    /// <summary>The agents, first choice first.</summary>
    public static IReadOnlyList<AgentId> Agents { get; } = [AgentId.From("antigravity"), AgentId.From("claude-code"), AgentId.From("codex")];

    /// <summary>The model family an agent runs when Sindri takes it by the order: a word in the model's id, never the id.</summary>
    /// <param name="agent">The agent.</param>
    /// <returns>The word, or null for an agent outside the order.</returns>
    public static string? Family(AgentId agent) => agent.Value switch
    {
        "antigravity" => "neon",
        "claude-code" => "opus",
        "codex" => "astra",
        _ => null,
    };

    /// <summary>The name a person reads for an agent.</summary>
    /// <param name="agent">The agent.</param>
    /// <returns>The name; the id itself for an agent Sindri has no name for.</returns>
    public static string Name(AgentId agent) => agent.Value switch
    {
        "claude-code" => "Claude Code",
        "codex" => "Codex",
        "cursor" => "Cursor",
        "antigravity" => "Antigravity",
        _ => agent.Value,
    };
}
