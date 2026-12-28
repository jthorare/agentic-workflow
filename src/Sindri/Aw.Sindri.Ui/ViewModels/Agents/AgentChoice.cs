namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>An agent the form can start .</summary>
/// <param name="Id">The wire id.</param>
/// <param name="Label">The name in the choice.</param>
/// <param name="Short">The name in the foot line: "Started claude in sindri."</param>
internal sealed record AgentChoice(string Id, string Label, string Short)
{
    /// <summary>Claude Code.</summary>
    internal static AgentChoice ClaudeCode { get; } = new("claude-code", "Claude Code", "claude");

    /// <summary>Codex.</summary>
    internal static AgentChoice Codex { get; } = new("codex", "Codex", "codex");

    /// <summary>The choices, in order.</summary>
    internal static IReadOnlyList<AgentChoice> All { get; } = [ClaudeCode, Codex, new("antigravity", "Antigravity", "agy")];

    /// <summary>The choices for <paramref name="ids"/>, in that order; all of them when Sindri does not say.</summary>
    internal static IReadOnlyList<AgentChoice> Of(IReadOnlyList<string>? ids) =>
        ids is null ? All : [.. ids.Select(static id => All.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.Ordinal))).OfType<AgentChoice>()];
}
