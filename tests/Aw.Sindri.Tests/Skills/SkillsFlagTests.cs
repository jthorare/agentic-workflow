using Aw.Kernel.Testing;
using Aw.Sindri.Host.Commands;

namespace Aw.Sindri.Tests.Skills;

/// <summary>'--skills &lt;dir&gt;' on 'wf validate' (#4915): the flag leaves the arguments and the folder reaches the composition as AW_SINDRI_SKILLS_DIR.</summary>
[Lane(TestLane.Unit)]
public sealed class SkillsFlagTests
{
    private static string? Nothing(string name) => name == "HOME" ? "/home/u" : null;

    [Fact]
    public void The_flag_is_taken_out_and_the_folder_is_the_environments()
    {
        var applied = SkillsFlag.Apply(["wf", "validate", "r.yaml", "--skills", "skills", "--json"], Nothing, "/work/repo").Value;

        Assert.Equal(["wf", "validate", "r.yaml", "--json"], applied.Args);
        Assert.Equal("/work/repo/skills", applied.Environment("AW_SINDRI_SKILLS_DIR"));
        Assert.Equal("/home/u", applied.Environment("HOME"));
    }

    [Fact]
    public void An_absolute_folder_stays_as_given()
    {
        var applied = SkillsFlag.Apply(["wf", "validate", "flow.json", "--skills", "/opt/skills"], Nothing, "/work/repo").Value;

        Assert.Equal(["wf", "validate", "flow.json"], applied.Args);
        Assert.Equal("/opt/skills", applied.Environment("AW_SINDRI_SKILLS_DIR"));
    }

    [Theory]
    [InlineData("wf", "test", "flow", "--skills", "x")]
    [InlineData("recipe", "validate", "r.yaml", "--skills", "x")]
    [InlineData("skill", "run", "review", "--skills", "x")]
    [InlineData("wf", "validate", "r.yaml")]
    public void Any_other_command_line_is_left_alone(params string[] args)
    {
        var applied = SkillsFlag.Apply(args, Nothing, "/work/repo").Value;

        Assert.Equal(args, applied.Args);
        Assert.Null(applied.Environment("AW_SINDRI_SKILLS_DIR"));
    }

    [Theory]
    [InlineData("wf", "validate", "r.yaml", "--skills")]
    [InlineData("wf", "validate", "r.yaml", "--skills", "--json")]
    public void A_flag_with_no_folder_is_a_usage_error(params string[] args) => Assert.True(SkillsFlag.Apply(args, Nothing, "/work/repo").IsError);
}
