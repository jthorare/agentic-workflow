namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>The names of the agents that can run as the Mate.</summary>
internal static class MateAgentWords
{
    /// <summary>The name of an agent.</summary>
    /// <param name="provider">Its wire id.</param>
    /// <returns>The name, or the id of one this app doesn't know.</returns>
    internal static string Name(string provider) => provider switch
    {
        "claude-code" => "Claude Code",
        "codex" => "Codex",
        "cursor" => "Cursor",
        "antigravity" => "Antigravity",
        _ => provider,
    };
}
