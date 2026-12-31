namespace Aw.Sindri.Core.SkillCatalog;

/// <summary>Which skills an agent loads for a session.</summary>
public interface IAgentSkills
{
    /// <summary>Whether the agent finds a skill or command that is typed by its name, by exact case.</summary>
    /// <param name="agent">The agent: 'claude-code', 'codex' or 'antigravity'. Any other has no skill.</param>
    /// <param name="skill">'name', or 'plugin:name' for Claude Code.</param>
    /// <param name="projects">Where the session may work, best first; the first folder that is there counts.</param>
    /// <param name="sandboxed">Whether the session has Sindri's own agent home.</param>
    /// <returns>True when it is installed.</returns>
    public bool Installed(string agent, string skill, IReadOnlyList<string> projects, bool sandboxed);

    /// <summary>What a person can type as '/name', sorted by name; a plugin's as 'plugin:name'.</summary>
    /// <param name="projects">Where the session may work, best first; the first folder that is there counts.</param>
    /// <returns>The installed skills with their one-line descriptions, without the ones a user can't type.</returns>
    public IReadOnlyList<InstalledSkill> List(IReadOnlyList<string> projects);
}
