using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Which typed '/name' Claude Code finds (issue 6782), on real folders, so the integration lane.</summary>
[Lane(TestLane.Integration)]
public sealed class ClaudeSkillsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("aw-claude-skills-").FullName;

    private string Config => Path.Combine(_root, "config");

    private string Project => Path.Combine(_root, "repo");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData("prChampion", true)]
    [InlineData("prchampion", false)]
    [InlineData("local", true)]
    [InlineData("older", true)]
    [InlineData("renamed", true)]
    [InlineData("tool:plug", true)]
    [InlineData("plug", true)]
    [InlineData("other:plug", false)]
    [InlineData("off", false)]
    [InlineData("tool:off", false)]
    [InlineData("missing", false)]
    [InlineData("shown", true)]
    [InlineData("hidden", false)]
    [InlineData("hiddencommand", false)]
    public void A_skill_is_installed_when_a_folder_claude_code_loads_holds_it_by_exact_name(string skill, bool installed)
    {
        Write(Config, "skills/prChampion/SKILL.md", "# x");
        Write(Project, ".claude/skills/local/SKILL.md", "# x");
        Write(Project, ".claude/skills/folder/SKILL.md", "---\nname: renamed\n---\n");
        Write(Config, "commands/older.md", "# x");
        Write(Config, "skills/shown/SKILL.md", "---\nuser-invocable: true\n---\n");
        Write(Config, "skills/hidden/SKILL.md", "---\ndescription: x\nuser-invocable: false\n---\n");
        Write(Config, "commands/hiddencommand.md", "---\nuser-invocable: false\n---\n");
        Write(_root, "plugins/tool/skills/plug/SKILL.md", "# x");
        Write(_root, "plugins/off/skills/off/SKILL.md", "# x");
        Write(Config, "plugins/installed_plugins.json", """{"version":2,"plugins":{"tool@market":[{"installPath":"ROOT/plugins/tool"}],"off@market":[{"installPath":"ROOT/plugins/off"}]}}"""
            .Replace("ROOT", _root, StringComparison.Ordinal));
        Write(Config, "settings.json", """{"enabledPlugins":{"tool@market":true,"off@market":false}}""");

        Assert.Equal(installed, new ClaudeSkills(Config, sandboxConfig: null).Installed(skill, [Path.Combine(_root, "no-worktree"), Project], sandboxed: false));
    }

    [Fact]
    public void The_list_holds_names_installed_accepts_with_their_first_description_line()
    {
        Write(Config, "skills/prChampion/SKILL.md", "---\ndescription: Gets a pull request merged\n---\n");
        Write(Project, ".claude/skills/folder/SKILL.md", "---\nname: renamed\ndescription: >\n  Folded words\n  more\n---\n");
        Write(Config, "commands/older.md", "# x");
        Write(Config, "skills/hidden/SKILL.md", "---\nuser-invocable: false\n---\n");
        Write(Config, "skills/long/SKILL.md", "---\ndescription: " + new string('a', 400) + "\n---\n");
        Write(_root, "plugins/tool/skills/plug/SKILL.md", "# x");
        Write(Config, "plugins/installed_plugins.json", """{"version":2,"plugins":{"tool@market":[{"installPath":"ROOT/plugins/tool"}]}}""".Replace("ROOT", _root, StringComparison.Ordinal));
        Write(Config, "settings.json", """{"enabledPlugins":{"tool@market":true}}""");
        var skills = new ClaudeSkills(Config, sandboxConfig: null);

        var listed = skills.List([Project], sandboxed: false);

        Assert.Equal(["folder", "long", "older", "prChampion", "renamed", "tool:plug"], listed.Select(static s => s.Name), StringComparer.Ordinal);
        Assert.All(listed, s => Assert.True(skills.Installed(s.Name, [Project], sandboxed: false), s.Name));
        Assert.Equal("Gets a pull request merged", listed.Single(static s => s.Name == "prChampion").Description);
        Assert.Equal("Folded words", listed.Single(static s => s.Name == "renamed").Description);
        Assert.Equal(new string('a', 160) + "...", listed.Single(static s => s.Name == "long").Description);
        Assert.Null(listed.Single(static s => s.Name == "older").Description);
    }

    [Fact]
    public void A_sandboxed_session_has_its_own_config_folder()
    {
        Write(Config, "skills/prChampion/SKILL.md", "# x");
        var skills = new ClaudeSkills(Config, Path.Combine(_root, "agent-home"));

        Assert.False(skills.Installed("prChampion", [Project], sandboxed: true));
    }

    private static void Write(string root, string name, string text)
    {
        var path = Path.Combine(root, name);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
