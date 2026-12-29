using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The skills each agent loads for a session, as its files say (issue 6782).</summary>
internal sealed class AgentSkills(ClaudeSkills claude) : IAgentSkills
{
    internal static AgentSkills For(string? sindriHome, Func<string, string?> environment, string home) => new(ClaudeSkills.For(sindriHome, environment, home));

    public bool Installed(string agent, string skill, IReadOnlyList<string> projects, bool sandboxed) =>
        string.Equals(agent, "claude-code", StringComparison.Ordinal) && claude.Installed(skill, projects, sandboxed);
}
