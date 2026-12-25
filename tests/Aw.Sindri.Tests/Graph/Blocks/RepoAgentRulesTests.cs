using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Testing.Skills;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>'repos[].workflow.agentRules' (issue 6324): the owner's build rules for a repo reach every agent step's first message.</summary>
[Lane(TestLane.Unit)]
public sealed class RepoAgentRulesTests
{
    private const string Rules = "Take the build lock before every build.";
    private static readonly NodeRunAddress _address = NodeRunAddress.Of(WorkflowRunId.Of(WorkflowSlug.From("board-plan-build"), 1, 1), NodeId.From("build"));
    private static readonly AgentStepTarget _target = new(ItemId.From("ITM-" + new string('a', 32)), AgentId.From("claude-code"), "/work/web");
    private static readonly RunAgentConfig _config = new("web", [], Agent: null, Prompt: string.Empty, new Dictionary<string, string>(StringComparer.Ordinal), TimeSpan.FromHours(2), [], Wall: null);
    private static readonly SindriProfile _profile = new(1, "thor");

    [Fact]
    public void The_repos_rules_end_the_brief_in_both_places_a_session_reads_it()
    {
        var request = RunAgentLaunches.RequestFor(_address, _target with { RepoRules = Rules }, _config, "Do the work.", []);

        Assert.StartsWith("Do the work.\n\n", request.Task!.Brief, StringComparison.Ordinal);
        Assert.EndsWith(Rules, request.Task.Brief, StringComparison.Ordinal);
        Assert.Equal(request.Task.Brief, request.Step!.Brief);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void A_repo_with_no_rules_leaves_the_brief_as_it_was(string? rules)
    {
        var request = RunAgentLaunches.RequestFor(_address, _target with { RepoRules = rules }, _config, "Do the work.", []);

        Assert.Equal("Do the work.", request.Task!.Brief);
    }

    [Fact]
    public void A_skill_step_gets_its_arguments_unchanged_by_the_rules()
    {
        var launch = new SkillLaunch(SkillFixtures.Review.Name, SkillTarget.ClaudeCode, SkillFixtures.Review, new Dictionary<string, string>(StringComparer.Ordinal) { ["pr"] = "42" });

        var without = RunSkillLaunches.RequestFor(_address, _target, _config, launch, pushApproved: false);
        var with = RunSkillLaunches.RequestFor(_address, _target with { RepoRules = Rules }, _config, launch, pushApproved: false);

        Assert.Equal("/review 42", with.Step!.Brief);
        Assert.Equal(without.Task!.Brief, with.Task!.Brief);
    }

    [Fact]
    public void Rules_longer_than_the_limit_are_a_profile_error_that_names_the_repo()
    {
        var tooLong = new string('x', ProfileRules.MaxAgentRules + 1);
        var error = ProfileRules.Check(_profile with { Repos = [new RepoEntry("web", "/w", Workflow: new() { AgentRules = tooLong })] }).Error;

        Assert.Equal(SindriErrors.ProfileInvalid.Code, error.Code);
        Assert.Contains("repos.web.workflow.agentRules: ", error.Message, StringComparison.Ordinal);
    }
}
