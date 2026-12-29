using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox.Credentials;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The skills each agent loads for a session, as its files say (issue 6782): Claude Code's by <see cref="ClaudeSkills"/>, Codex's and Antigravity's as
/// folders 'skills/&lt;name&gt;/SKILL.md'. An agent with no rule here has no skill. A plugin's skill of Codex or Antigravity doesn't count.
/// </summary>
/// <param name="claude">Claude Code's skills.</param>
/// <param name="home">The person's home folder.</param>
/// <param name="codex">Codex's home of a session with no sandbox.</param>
/// <param name="sandboxCodex">The one of a sandboxed session, or null.</param>
internal sealed class AgentSkills(ClaudeSkills claude, string home, string codex, string? sandboxCodex) : IAgentSkills
{
    internal static AgentSkills For(string? sindriHome, Func<string, string?> environment, string home) =>
        new(
            ClaudeSkills.For(sindriHome, environment, home),
            home,
            environment("CODEX_HOME") is { Length: > 0 } set ? set : Path.Combine(home, ".codex"),
            sindriHome is null ? null : AgentHomes.For(sindriHome, AgentId.From("codex")));

    public bool Installed(string agent, string skill, IReadOnlyList<string> projects, bool sandboxed)
    {
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentNullException.ThrowIfNull(projects);
        var project = projects.FirstOrDefault(Directory.Exists);
        return agent switch
        {
            "claude-code" => claude.Installed(skill, projects, sandboxed),
            "codex" => Any(skill, [.. Codex(sandboxed), .. In(project, ".agents", ".codex")]),
            "antigravity" => Any(skill, [.. Antigravity(sandboxed), .. In(project, ".agents")]),
            _ => false,
        };
    }

    // why: a sandboxed session has the agent home Sindri made for it, and not the person's other folders
    private string[] Codex(bool sandboxed) => sandboxed && sandboxCodex is not null ? [sandboxCodex] : [codex, Path.Combine(home, ".agents")];

    // why: Antigravity has no home of Sindri's own; a sandboxed session gets the person's '.gemini/config'
    private string[] Antigravity(bool sandboxed)
    {
        var config = Path.Combine(home, ".gemini", "config");
        return sandboxed ? [config] : [config, Path.Combine(home, ".gemini"), Path.Combine(home, ".agents")];
    }

    private static IEnumerable<string> In(string? project, params string[] folders) => project is null ? [] : folders.Select(f => Path.Combine(project, f));

    private static bool Any(string skill, IReadOnlyList<string> roots) => roots.Any(root => Has(Path.Combine(root, "skills"), skill));

    private static bool Has(string folder, string skill)
    {
        try
        {
            return Directory.Exists(folder) && Directory.EnumerateDirectories(folder).Any(d => string.Equals(NameOf(d), skill, StringComparison.Ordinal));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // why: both apps know a skill by the 'name' of its front matter, else by its folder, and skip a file that has no front matter
    private static string? NameOf(string folder)
    {
        var file = Path.Combine(folder, "SKILL.md");
        try
        {
            return !File.Exists(file) || !string.Equals(File.ReadLines(file).FirstOrDefault()?.TrimEnd(), "---", StringComparison.Ordinal) ? null
                : ClaudeSkills.Front(file, "name") is { Length: > 0 } name ? name
                : Path.GetFileName(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;   // one file that can't be read hides only that skill
        }
    }
}
