namespace Aw.Sindri.Core.Boards;

/// <summary>Which skills Claude Code loads for a session.</summary>
public interface IAgentSkills
{
    /// <summary>Whether a typed '/name' finds a skill or command, by exact case.</summary>
    /// <param name="skill">'name' or 'plugin:name'.</param>
    /// <param name="projects">Where the session may work, best first; the first folder that is there counts.</param>
    /// <param name="sandboxed">Whether the session has Sindri's own agent home.</param>
    /// <returns>True when it is installed.</returns>
    public bool Installed(string skill, IReadOnlyList<string> projects, bool sandboxed);

    /// <summary>The skills and commands <see cref="Installed"/> accepts there, each once, by name. A plugin's are listed as 'plugin:name' only.</summary>
    /// <param name="projects">Where the session may work, best first; the first folder that is there counts.</param>
    /// <param name="sandboxed">Whether the session has Sindri's own agent home.</param>
    /// <returns>The skills.</returns>
    public IReadOnlyList<AgentSkill> List(IReadOnlyList<string> projects, bool sandboxed);
}
