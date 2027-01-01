using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Resources;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Resources;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A 'run_agent' node's launch (PR 7): the node-run address, the branch and session names, and the unattended request.</summary>
[Lane(TestLane.Unit)]
public sealed class RunAgentLaunchTests
{
    private static readonly NodeRunAddress _address = NodeRunAddress.Of(WorkflowRunId.From("walk@1:12"), NodeId.From("check"));
    private static readonly AgentStepTarget _target = new(ItemId.From("ITM-0192f0c1a2b37c4d8e9f00112233aabb"), AgentId.From("claude-code"), "/work/web", RepoName.From("web"));

    private static RunAgentConfig Config(string? agent = null) =>
        new("web", [], agent, "check it", new Dictionary<string, string>(StringComparer.Ordinal) { ["ok"] = "boolean" }, TimeSpan.FromMinutes(45), [], Wall: null);

    [Fact]
    public void The_branch_is_wf_slug_run_and_the_session_name_uses_the_launch_id()
    {
        var session = LaunchSessionName.For(_address.Launch());

        Assert.Equal("wf/walk/1-12-check", _address.Branch);
        Assert.Equal("wf/walk/1-12-check", _address.RefNamespace);   // the session may write its own node's refs and no other branch of the workflow
        Assert.Equal("wf/walk/1-12-check/work", _address.WorkBranch);
        Assert.StartsWith(_address.RefNamespace + "/", _address.WorkBranch, StringComparison.Ordinal);
        Assert.NotEqual(NodeRunAddress.Of(WorkflowRunId.From("walk@1:12"), NodeId.From("fix")).RefNamespace, _address.RefNamespace, StringComparer.Ordinal);
        Assert.StartsWith("snd-LCH-", session, StringComparison.Ordinal);
        foreach (var name in new[] { _address.Branch, _address.WorkBranch, session, _address.ShortRun, RunAgentLaunches.WorktreeFor(_address, "/work/web") })
        {
            Assert.DoesNotContain(':', name);
            Assert.DoesNotContain('@', name);
        }
    }

    [Fact]
    public void Agy_nodes_use_the_print_form_and_the_worktrees_report_permissions()
    {
        var config = RunAgentConfig.Parse(new System.Text.Json.Nodes.JsonObject { ["repo"] = "web", ["prompt"] = "check", ["agent"] = "agy" }).Value;
        var request = RunAgentLaunches.RequestFor(_address, _target, config, "brief", []);
        Assert.Equal("antigravity", request.Agent.Value);
        var entry = ConfigEntry();
        var args = Core.Launch.Argv.ArgvBuilder.Build(entry, LaunchMode.Open,
            new Core.Launch.Argv.ArgvInputs(request.Item, request.Worktree!, "test", "brief", Step: request.Step)).Value;
        Assert.Equal("agy", args[0]);
        Assert.Equal("--print", args[^2]);
        Assert.Equal("brief", args[^1]);
        Assert.Contains(args, static a => a.Contains("command(sindri workflow complete)", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_step_may_push_and_antigravity_policy_maps_the_tools_to_commands()
    {
        var config = RunAgentConfig.Parse(new System.Text.Json.Nodes.JsonObject { ["repo"] = "web", ["prompt"] = "ship", ["agent"] = "agy", ["allowPush"] = true }).Value;
        var baseRequest = RunAgentLaunches.RequestFor(_address, _target, config, "brief", ["github"]);
        var unapproved = RunAgentLaunches.WithPush(baseRequest, pushApproved: false);
        var approved = RunAgentLaunches.WithPush(baseRequest, pushApproved: true);

        Assert.False(unapproved.GithubPushApproved);
        Assert.Null(unapproved.Step!.Policy!.Github);
        Assert.Contains("Bash(git push:*)", unapproved.Step.Policy.AllowedTools, StringComparer.Ordinal);

        Assert.True(approved.GithubPushApproved);
        Assert.Equal(GithubCredentials.AgentApp, approved.Step!.Policy!.Github);
        Assert.Contains("Bash(git push:*)", approved.Step.Policy.AllowedTools, StringComparer.Ordinal);
        Assert.Contains("Bash(gh pr:*)", approved.Step.Policy.AllowedTools, StringComparer.Ordinal);
        Assert.Contains("Bash(gh issue:*)", approved.Step.Policy.AllowedTools, StringComparer.Ordinal);

        var entry = ConfigEntry();
        var args = Core.Launch.Argv.ArgvBuilder.Build(entry, LaunchMode.Open,
            new Core.Launch.Argv.ArgvInputs(approved.Item, approved.Worktree!, "test", "brief", Step: approved.Step)).Value;
        Assert.Contains(args, static a => a.Contains("command(git push)", StringComparison.Ordinal));
        Assert.Contains(args, static a => a.Contains("command(gh pr)", StringComparison.Ordinal));
        Assert.Contains(args, static a => a.Contains("command(gh issue)", StringComparison.Ordinal));
    }

    [Fact]
    public void Agy_run_skill_nodes_normalize_agent_keep_slash_commands_and_build_valid_interactive_argv()
    {
        var skillConfig = RunSkillConfig.Parse(new System.Text.Json.Nodes.JsonObject
        {
            ["skill"] = "review",
            ["repo"] = "web",
            ["inputs"] = new System.Text.Json.Nodes.JsonObject { ["pr"] = "42" },
            ["agent"] = "agy",
            ["timeout"] = "2h",
        }).Value;
        Assert.Equal("antigravity", skillConfig.Agent);
        var agentConfig = new RunAgentConfig(skillConfig.Repo, [], skillConfig.Agent, string.Empty, new Dictionary<string, string>(StringComparer.Ordinal), skillConfig.Timeout, skillConfig.Connections, Wall: null);
        var launch = new Core.Skills.SkillLaunch("review", SkillLaunches.TargetOf(AgentId.From(skillConfig.Agent!)), Testing.Skills.SkillFixtures.Review, skillConfig.Inputs);
        var request = RunSkillLaunches.RequestFor(_address, _target, agentConfig, launch, pushApproved: false);

        Assert.Equal("antigravity", request.Agent.Value);
        Assert.Equal("/review 42", request.Step!.Brief);
        Assert.True(request.Step.Policy!.TurnMarkers);
        var args = Core.Launch.Argv.ArgvBuilder.Build(ConfigEntry(), LaunchMode.Open,
            new Core.Launch.Argv.ArgvInputs(request.Item, request.Worktree!, "test", request.Step.Brief!, Step: request.Step)).Value;
        Assert.Equal("agy", args[0]);
        Assert.DoesNotContain("--disable-slash-commands", args, StringComparer.Ordinal);
        Assert.Equal("--prompt-interactive", args[^2]);   // #5628: skill Steps (TurnMarkers) stay interactive across multi-turn waits
        Assert.Equal("/review 42", args[^1]);
    }

    [Fact]
    public void Agy_nodes_with_a_picked_model_emit_model_flag_alongside_settings_and_print_for_run_agent_and_interactive_for_run_skill()
    {
        var entry = ConfigEntry();
        var agentConfig = RunAgentConfig.Parse(new System.Text.Json.Nodes.JsonObject { ["repo"] = "web", ["prompt"] = "check", ["agent"] = "agy" }).Value;
        var agentRequest = RunAgentLaunches.RequestFor(_address, _target, agentConfig, "brief", []);
        var agentWithModel = agentRequest with { Step = agentRequest.Step! with { Model = "gemini-4-carbon-medium" } };
        var agentArgs = Core.Launch.Argv.ArgvBuilder.Build(entry, LaunchMode.Open,
            new Core.Launch.Argv.ArgvInputs(agentWithModel.Item, agentWithModel.Worktree!, "test", "brief", Step: agentWithModel.Step)).Value;

        Assert.Equal("agy", agentArgs[0]);
        Assert.Equal("--model", agentArgs[1]);
        Assert.Equal("gemini-4-carbon-medium", agentArgs[2]);
        Assert.Equal("--settings", agentArgs[3]);
        Assert.Contains("--disable-slash-commands", agentArgs, StringComparer.Ordinal);
        Assert.Equal("--print", agentArgs[^2]);
        Assert.Equal("brief", agentArgs[^1]);

        var skillConfig = RunSkillConfig.Parse(new System.Text.Json.Nodes.JsonObject
        {
            ["skill"] = "review",
            ["repo"] = "web",
            ["inputs"] = new System.Text.Json.Nodes.JsonObject { ["pr"] = "42" },
            ["agent"] = "agy",
            ["timeout"] = "2h",
        }).Value;
... (+124 lines) [see remaining: rtk proxy git show origin/main:tests/Aw.Sindri.Tests/Launch/RunAgentLaunchTests.cs | tail -n +138]
