using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Which skills Codex and Antigravity find (issue 6782), on real folders, so the integration lane. The folders are what both apps listed on 2026-12-28.</summary>
[Lane(TestLane.Integration)]
public sealed class AgentSkillsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("aw-agent-skills-").FullName;

    private string Home => Path.Combine(_root, "home");

    private string Project => Path.Combine(_root, "repo");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData("codex", "home/.codex/skills", true)]
    [InlineData("codex", "home/.agents/skills", true)]
    [InlineData("codex", "repo/.agents/skills", true)]
    [InlineData("codex", "repo/.codex/skills", true)]
    [InlineData("codex", "home/.gemini/config/skills", false)]
    [InlineData("codex", "home/.claude/skills", false)]
    [InlineData("antigravity", "home/.gemini/config/skills", true)]
    [InlineData("antigravity", "home/.gemini/skills", true)]
    [InlineData("antigravity", "home/.agents/skills", true)]
    [InlineData("antigravity", "repo/.agents/skills", true)]
    [InlineData("antigravity", "home/.codex/skills", false)]
    [InlineData("claude-code", "home/.claude/skills", true)]
    [InlineData("claude-code", "repo/.claude/skills", true)]
    [InlineData("claude-code", "repo/.agents/skills", false)]
    [InlineData("claude-code", "home/.codex/skills", false)]
    [InlineData("cursor", "home/.agents/skills", false)]
    public void An_agent_finds_a_skill_only_in_its_own_folders(string agent, string folder, bool installed)
    {
        Write(folder + "/prChampion", "---\nname: prChampion\ndescription: x\n---\n");

        Assert.Equal(installed, Skills().Installed(agent, "prChampion", [Path.Combine(_root, "no-worktree"), Project], sandboxed: false));
        Assert.False(Skills().Installed(agent, "prchampion", [Project], sandboxed: false));
    }

    // why: both apps know a skill by the name in its front matter, and one with no front matter not at all
    [Theory]
    [InlineData("folder", false)]
    [InlineData("renamed", true)]
    [InlineData("nameless", true)]
    [InlineData("bare", false)]
    [InlineData("hidden", true)]
    [InlineData("plug:renamed", false)]
    public void The_name_in_the_front_matter_counts(string skill, bool installed)
    {
        Write("repo/.agents/skills/folder", "---\nname: \"renamed\"\ndescription: x\n---\n");
        Write("repo/.agents/skills/nameless", "---\ndescription: x\n---\n");
        Write("repo/.agents/skills/bare", "# x\n");
        Write("repo/.agents/skills/hidden", "---\nname: hidden\nuser-invocable: false\n---\n");

        Assert.Equal((installed, installed), (Skills().Installed("codex", skill, [Project], sandboxed: false), Skills().Installed("antigravity", skill, [Project], sandboxed: false)));
    }

    [Fact]
    public void Codex_reads_the_home_that_CODEX_HOME_names()
    {
        Write("elsewhere/skills/prChampion", "---\nname: prChampion\n---\n");

        Assert.True(Skills(name => string.Equals(name, "CODEX_HOME", StringComparison.Ordinal) ? Path.Combine(_root, "elsewhere") : null).Installed("codex", "prChampion", [], sandboxed: false));
    }

    [Theory]
    [InlineData("mine", false)]
    [InlineData("shared", false)]
    [InlineData("boxed", true)]
    public void A_sandboxed_codex_has_its_own_home(string skill, bool installed)
    {
        Write("home/.codex/skills/mine", "---\nname: mine\n---\n");
        Write("home/.agents/skills/shared", "---\nname: shared\n---\n");
        Write("sindri/agent-homes/codex/skills/boxed", "---\nname: boxed\n---\n");

        Assert.Equal(installed, Skills().Installed("codex", skill, [Project], sandboxed: true));
    }

    [Fact]
    public void A_sandboxed_antigravity_has_only_the_projects_skills()
    {
        Write("home/.gemini/config/skills/mine", "---\nname: mine\n---\n");
        Write("repo/.agents/skills/ours", "---\nname: ours\n---\n");

        Assert.False(Skills().Installed("antigravity", "mine", [Project], sandboxed: true));
        Assert.True(Skills().Installed("antigravity", "ours", [Project], sandboxed: true));
    }

    private AgentSkills Skills(Func<string, string?>? environment = null) => AgentSkills.For(Path.Combine(_root, "sindri"), environment ?? (static _ => null), Home);

    private void Write(string folder, string text)
    {
        var path = Path.Combine(_root, folder);
        _ = Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "SKILL.md"), text);
    }
}
