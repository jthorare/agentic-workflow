using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>
/// The 'meta_gate_run' block (D12, boards PR 5): it reads its config, asks the aw-meta port and leaves by 'passed', 'failed' or 'no_team';
/// a test run records the gate and the merge instead of running them; only the human starts a draft revision that merges.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class MetaGateRunBlockTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed class ScriptedGates(Result<MetaGateVerdict> answer) : IMetaGatePort
    {
        public List<MetaGateAsk> Asks { get; } = [];

        public ValueTask<Result<MetaGateVerdict>> Run(MetaGateAsk ask, CancellationToken cancellationToken)
        {
            Asks.Add(ask);
            return ValueTask.FromResult(answer);
        }
    }

    private static readonly MetaGateVerdict _green = new(MetaGateOutcome.Passed, "aw-dec16", "gate run 3: PASS", [new MetaGateCheck("build", Ok: true, "/logs/build.log")]);

    private static Task<Result<BlockResult>> Run(IMetaGatePort port, JsonObject config) =>
        new MetaGateRunBlock(port).Execute(BlockFakes.Context(config), Token).AsTask();

    private static JsonObject Config(string action, JsonNode? pr = null, string repo = "web") =>
        new() { ["repo"] = repo, ["pr"] = pr ?? 42, ["action"] = action };

    [Fact]
    public async Task A_gate_asks_the_port_for_the_pull_request_and_leaves_by_passed_with_the_verdict()
    {
        var port = new ScriptedGates(_green);

        var result = await Run(port, Config("gate"));

        Assert.True(result.IsSuccess);
        Assert.Equal([MetaGateRunBlock.PassedBranch], result.Value.Taken, StringComparer.Ordinal);
        var ask = Assert.Single(port.Asks);
        Assert.Equal(new MetaGateAsk(WorkflowRunId.From("wf@1:1"), "web", 42, MetaGateAction.Gate, Team: null), ask);
        Assert.Equal("passed", result.Value.Outputs["outcome"]!.GetValue<string>());
        Assert.Equal("aw-dec16", result.Value.Outputs["team"]!.GetValue<string>());
        Assert.Equal("gate run 3: PASS", result.Value.Outputs["detail"]!.GetValue<string>());
        var check = Assert.Single(result.Value.Outputs["checks"]!.AsArray())!.AsObject();
        Assert.Equal(("build", true, "/logs/build.log"), (check["name"]!.GetValue<string>(), check["ok"]!.GetValue<bool>(), check["detail"]!.GetValue<string>()));
        Assert.False(result.Value.Outputs.ContainsKey("sha"));
    }

    [Theory]
    [InlineData("check", MetaGateAction.Check)]
    [InlineData("gate", MetaGateAction.Gate)]
    [InlineData("merge", MetaGateAction.Merge)]
    public async Task Each_action_word_asks_for_its_verb(string word, MetaGateAction action)
    {
        var port = new ScriptedGates(_green);

        _ = await Run(port, Config(word));

        Assert.Equal(action, Assert.Single(port.Asks).Action);
    }

    [Fact]
    public async Task A_pull_request_given_as_text_with_a_hash_and_a_named_team_reach_the_port()
    {
        var port = new ScriptedGates(_green);
        var config = Config("check", pr: "#7");
        config["team"] = "  boards  ";

        _ = await Run(port, config);

        var ask = Assert.Single(port.Asks);
        Assert.Equal((7, "boards"), (ask.Pr, ask.Team));
    }

    [Fact]
    public async Task A_red_gate_leaves_by_failed_and_a_merge_hands_on_the_sha()
    {
        var red = await Run(new ScriptedGates(new MetaGateVerdict(MetaGateOutcome.Failed, "aw-dec16", "gate run 4: CONFLICT", [])), Config("gate"));
        var merged = await Run(new ScriptedGates(new MetaGateVerdict(MetaGateOutcome.Passed, "aw-dec16", "merged #42", [], Sha: "abc123")), Config("merge"));

        Assert.Equal([MetaGateRunBlock.FailedBranch], red.Value.Taken, StringComparer.Ordinal);
        Assert.Equal("failed", red.Value.Outputs["outcome"]!.GetValue<string>());
        Assert.Equal("abc123", merged.Value.Outputs["sha"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_repo_no_team_gates_leaves_by_no_team_so_the_workflow_goes_on()
    {
        var result = await Run(new ScriptedGates(MetaGateVerdict.NoTeam("no aw-meta team gates /home/owner/web")), Config("gate"));

        Assert.True(result.IsSuccess);
        Assert.Equal([MetaGateRunBlock.NoTeamBranch], result.Value.Taken, StringComparer.Ordinal);
        Assert.Equal("no_team", result.Value.Outputs["outcome"]!.GetValue<string>());
        Assert.Equal("no aw-meta team gates /home/owner/web", result.Value.Outputs["detail"]!.GetValue<string>());
        Assert.False(result.Value.Outputs.ContainsKey("team"));
        Assert.Empty(result.Value.Outputs["checks"]!.AsArray());
    }

    [Theory]
    [InlineData("""{"pr":42,"action":"gate"}""", "repo")]
    [InlineData("""{"repo":"  ","pr":42,"action":"gate"}""", "repo")]
    [InlineData("""{"repo":"web","pr":0,"action":"gate"}""", "pr")]
    [InlineData("""{"repo":"web","pr":"forty-two","action":"gate"}""", "pr")]
    [InlineData("""{"repo":"web","pr":42,"action":"deploy"}""", "action")]
    [InlineData("""{"repo":"web","pr":42,"action":"gate","team":"--all"}""", "team")]
    public async Task A_config_it_cannot_use_fails_the_node_and_asks_nothing(string json, string field)
    {
        var port = new ScriptedGates(_green);

        var result = await Run(port, JsonNode.Parse(json)!.AsObject());

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.GraphBlockFailed.Code, result.Error.Code);
        Assert.Contains(field, result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(port.Asks);
    }

    [Fact]
    public async Task An_error_from_the_port_fails_the_node_with_its_reason()
    {
        var result = await Run(new ScriptedGates(SindriErrors.GraphBlockFailed.With("aw-meta gate-run exited 2 (AW-META-004)")), Config("gate"));

        Assert.True(result.IsError);
        Assert.Contains("AW-META-004", result.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("check", true)]
    [InlineData("merge", true)]
    [InlineData("{{triage.action}}", false)]
    [InlineData("Merge", false)]
    public void The_action_must_be_one_literal_word_so_a_start_can_tell_a_merge(string action, bool fits)
    {
        var problems = new MetaGateRunBlock(new ScriptedGates(_green)).CheckConfig(Config(action));

        Assert.Equal(fits, problems.Count == 0);
        Assert.All(problems, static p => Assert.Equal("action", p.Field));
    }

    [Fact]
    public async Task A_test_run_runs_a_check_for_real_and_records_a_gate_and_a_merge()
    {
        var live = new ScriptedGates(_green);
        var fenced = GraphFence.MetaGate(live);
        var lines = GraphTestRecorder.Begin();
        try
        {
            var check = await fenced.Run(new MetaGateAsk(WorkflowRunId.From("wf@1:1"), "web", 42, MetaGateAction.Check, Team: null), Token);
            var gate = await fenced.Run(new MetaGateAsk(WorkflowRunId.From("wf@1:1"), "web", 42, MetaGateAction.Gate, Team: null), Token);
            var merge = await fenced.Run(new MetaGateAsk(WorkflowRunId.From("wf@1:1"), "web", 42, MetaGateAction.Merge, Team: null), Token);

            Assert.Equal(MetaGateAction.Check, Assert.Single(live.Asks).Action);
            Assert.Equal(["would have: aw-meta gate-run 42 for 'web'", "would have: aw-meta merge-run 42 for 'web'"], lines, StringComparer.Ordinal);
            Assert.Equal(MetaGateOutcome.Passed, check.Value.Outcome);
            Assert.Equal((MetaGateOutcome.Passed, MetaGateOutcome.Passed), (gate.Value.Outcome, merge.Value.Outcome));
            Assert.Null(merge.Value.Sha);
        }
        finally
        {
            GraphTestRecorder.End();
        }
    }

    [Fact]
    public async Task Outside_a_test_run_the_fence_passes_every_verb_through()
    {
        var live = new ScriptedGates(_green);

        _ = await GraphFence.MetaGate(live).Run(new MetaGateAsk(WorkflowRunId.From("wf@1:1"), "web", 42, MetaGateAction.Merge, Team: null), Token);

        Assert.Equal(MetaGateAction.Merge, Assert.Single(live.Asks).Action);
    }

    private static GraphSpec Spec(string action) => new(Version: 1, "Settle", Description: null, "unlimited", Resources: null,
        [new GraphNode(NodeId.From("start"), "manual", Title: null, [], OnFailure: null), new GraphNode(NodeId.From("gate"), MetaGateRunBlock.TypeName, Title: null, Config(action), OnFailure: null)],
        [new GraphEdge(NodeId.From("start"), Output: null, NodeId.From("gate"))]);

    [Theory]
    [InlineData(CallerClass.Session, true, "merge", true)]
    [InlineData(CallerClass.Service, true, "merge", true)]
    [InlineData(CallerClass.Session, true, "{{x.action}}", true)]
    [InlineData(CallerClass.Human, true, "merge", false)]
    [InlineData(CallerClass.Session, false, "merge", false)]
    [InlineData(CallerClass.Session, true, "gate", false)]
    [InlineData(CallerClass.Session, true, "check", false)]
    public void Only_the_human_starts_a_draft_revision_that_merges(CallerClass caller, bool draft, string action, bool refused) =>
        Assert.Equal(refused, RunSkillStartGuard.Refusal(Spec(action), caller, draft, static _ => false) is not null);

    [Fact]
    public void The_block_is_in_its_registry_group_with_its_three_branches()
    {
        var block = Assert.Single(GraphBlockRegistry.MetaGateBlocks(new ScriptedGates(_green)));

        Assert.Equal(MetaGateRunBlock.TypeName, block.Type);
        Assert.Equal(["passed", "failed", "no_team"], block.OutputsFor([]).BranchNames, StringComparer.Ordinal);
    }
}
