using Aw.Kernel.Testing;
using Aw.Sindri.Core.Execution;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Resources;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Resources;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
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
        var launch = new Core.Skills.SkillLaunch("review", Infrastructure.Workflows.Activities.SkillLaunches.TargetOf(AgentId.From(skillConfig.Agent!)), Testing.Skills.SkillFixtures.Review, skillConfig.Inputs);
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
        var skillAgentConfig = new RunAgentConfig(skillConfig.Repo, [], skillConfig.Agent, string.Empty, new Dictionary<string, string>(StringComparer.Ordinal), skillConfig.Timeout, skillConfig.Connections, Wall: null);
        var launch = new Core.Skills.SkillLaunch("review", Infrastructure.Workflows.Activities.SkillLaunches.TargetOf(AgentId.From(skillConfig.Agent!)), Testing.Skills.SkillFixtures.Review, skillConfig.Inputs);
        var skillRequest = RunSkillLaunches.RequestFor(_address, _target, skillAgentConfig, launch, pushApproved: false);
        var skillWithModel = skillRequest with { Step = skillRequest.Step! with { Model = "gemini-4-neon-high" } };
        var skillArgs = Core.Launch.Argv.ArgvBuilder.Build(entry, LaunchMode.Open,
            new Core.Launch.Argv.ArgvInputs(skillWithModel.Item, skillWithModel.Worktree!, "test", skillWithModel.Step.Brief!, Step: skillWithModel.Step)).Value;

        Assert.Equal("agy", skillArgs[0]);
        Assert.Equal("--model", skillArgs[1]);
        Assert.Equal("gemini-4-neon-high", skillArgs[2]);
        Assert.Equal("--settings", skillArgs[3]);
        Assert.DoesNotContain("--disable-slash-commands", skillArgs, StringComparer.Ordinal);
        Assert.Equal("--prompt-interactive", skillArgs[^2]);
        Assert.Equal("/review 42", skillArgs[^1]);
    }

    [Fact]
    public void A_run_agent_node_may_not_ask_at_its_terminal_and_a_run_skill_session_still_may()
    {
        var agent = RunAgentLaunches.RequestFor(_address, _target, Config(), "brief", []);
        var skillConfig = new RunAgentConfig("web", [], Agent: null, string.Empty, new Dictionary<string, string>(StringComparer.Ordinal), TimeSpan.FromHours(2), [], Wall: null);
        var launch = new Core.Skills.SkillLaunch("review", Infrastructure.Workflows.Activities.SkillLaunches.TargetOf(AgentId.From("claude-code")), Testing.Skills.SkillFixtures.Review, new Dictionary<string, string>(StringComparer.Ordinal) { ["pr"] = "42" });
        var skill = RunSkillLaunches.RequestFor(_address, _target, skillConfig, launch, pushApproved: false);

        Assert.Equal(["AskUserQuestion"], agent.Step!.Policy!.DeniedTools);   // nobody sits at a node's terminal: a question there hangs the run (issue 6647)
        Assert.Null(skill.Step!.Policy!.DeniedTools);   // a skill session's turn end is shown in Needs you, and its owner answers
    }

    private static AgentEntry ConfigEntry() =>
        Launch.Config.LauncherText.Entry(Launch.Config.LauncherText.Strict("""{ "schema": 1 }"""), "antigravity");

    [Fact]
    public void The_launch_id_is_the_same_on_a_replay_and_differs_per_node_and_item()
    {
        var again = NodeRunAddress.Of(WorkflowRunId.From("walk@1:12"), NodeId.From("check"));
        var other = NodeRunAddress.Of(WorkflowRunId.From("walk@1:12"), NodeId.From("fix"));
        var item = NodeRunAddress.Of(WorkflowRunId.From("walk@1:12"), NodeId.From("check"), itemIndex: 2);
        var next = NodeRunAddress.Of(WorkflowRunId.From("walk@1:13"), NodeId.From("check"));

        Assert.Equal(_address.Launch(), again.Launch());
        Assert.Equal(4, new[] { _address.Launch(), other.Launch(), item.Launch(), next.Launch() }.Distinct().Count());
        Assert.Equal("wf/walk/1-12-check-2", item.Branch);
        Assert.Equal("walk", _address.Workflow.Value);
    }

    [Fact]
    public void A_node_launch_carries_its_address_and_is_unattended_in_a_fresh_worktree()
    {
        var request = RunAgentLaunches.RequestFor(_address, _target, Config(), "the brief", ["github"]);

        Assert.Equal(_address, request.Node);
        Assert.Equal(_address.Launch(), request.Launch);
        Assert.False(request.Attended);
        Assert.Equal(LaunchMode.Open, request.Mode);
        Assert.Null(request.Instance);
        Assert.Null(request.Run);
        Assert.Equal("/work/web", request.RepoPath);
        Assert.Equal("/work/web/.claude/worktrees/wf-walk-1-12-check", request.Worktree);
        Assert.Equal(["github"], request.Task!.HostGroups);
        Assert.Equal("the brief", request.Task.Brief);
        Assert.Equal("boolean", request.Task.Outputs["ok"]);
        Assert.Equal(request.Worktree, request.Step!.Policy!.WritablePath);
        Assert.Equal(StepPermissionMode.Default, request.Step.Policy.Mode);
        Assert.Contains("Bash(git commit:*)", request.Step.Policy.AllowedTools, StringComparer.Ordinal);
        Assert.Contains("Bash(sindri workflow complete:*)", request.Step.Policy.AllowedTools, StringComparer.Ordinal);
        Assert.Contains("mcp__sindri", request.Step.Policy.AllowedTools, StringComparer.Ordinal);   // the node may call every tool of Sindri's MCP
        Assert.Equal("the brief", request.Step.Brief);
        Assert.Equal(TimeSpan.FromMinutes(45), request.StepTimeout);
    }

    [Fact]
    public void RequestFor_puts_the_provisioned_mounts_and_limits_on_the_task()
    {
        var resources = new ProvisionedResources(new Dictionary<string, string>(StringComparer.Ordinal), [new ResourceMount("resources", "/home/s/resources/workflow/web")], new ResourceLimitOverride(Memory: "2GiB"));

        var request = RunAgentLaunches.WithResources(RunAgentLaunches.RequestFor(_address, _target, Config(), "b", []), resources);

        Assert.Equal("/home/s/resources/workflow/web", Assert.Single(request.Task!.ResourceMounts!).HostPath);
        Assert.Equal("2GiB", request.Task.ResourceLimits!.Memory);
        Assert.Null(RunAgentLaunches.RequestFor(_address, _target, Config(), "b", []).Task!.ResourceMounts);
    }

    [Fact]
    public void A_nodes_agent_overrides_the_target_and_an_attended_launch_keeps_a_null_node_run()
    {
        var codex = RunAgentLaunches.RequestFor(_address, _target, Config("codex"), "b", []);
        var attended = A.LaunchRequest().Build();

        Assert.Equal(AgentId.From("codex"), codex.Agent);
        Assert.Null(attended.Node);
        Assert.Null(attended.Task);
        Assert.Null(attended.Run);
        Assert.True(attended.Attended);
    }

    [Fact]
    public void The_brief_names_the_prompt_the_outputs_and_the_exact_report_command()
    {
        var token = RunToken.For(entry: 3, number: 1);

        var brief = RunAgentBrief.Render(_address, token, Config());

        Assert.Contains("check it", brief, StringComparison.Ordinal);
        Assert.Contains("sindri workflow complete walk@1:12 --run 3.1 --outcome done --output fact:ok=$AW_SINDRI_RUN_DIR/.sindri-out/ok", brief, StringComparison.Ordinal);
        Assert.Equal(brief, RunAgentBrief.Render(_address, token, Config()));
    }

    [Fact]
    public void The_report_token_is_the_nodes_place_in_the_spec_and_the_items_number()
    {
        var spec = new GraphSpec(Version: 1, "t", Description: null, "unlimited", Resources: null,
            [new GraphNode(NodeId.From("start"), "manual", Title: null, Config: []), new GraphNode(NodeId.From("check"), "run_agent", Title: null, Config: [])], []);

        var token = RunAgentWire.TokenOf(spec, NodeId.From("check"), itemIndex: 0);

        Assert.Equal(RunToken.For(entry: 2, number: 1), token);
        Assert.Equal(RunToken.For(entry: 2, number: 3), RunAgentWire.TokenOf(spec, NodeId.From("check"), itemIndex: 2));
        Assert.Null(RunAgentWire.TokenOf(spec, NodeId.From("nope"), itemIndex: 0));
        var found = RunAgentWire.NodeOf(spec, RunToken.For(entry: 2, number: 3));
        Assert.Equal(NodeId.From("check"), found!.Value.Node.Id);
        Assert.Equal(2, found.Value.ItemIndex);
        Assert.Null(RunAgentWire.NodeOf(spec, RunToken.For(entry: 9, number: 1)));
    }
}
