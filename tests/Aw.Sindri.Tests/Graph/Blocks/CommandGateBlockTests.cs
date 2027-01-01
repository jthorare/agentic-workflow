using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>The 'command_gate' block: a low-risk command runs, a high-risk one runs only behind a person's yes, a test run starts no process, and only the human starts a workflow that has one.</summary>
[Lane(TestLane.Unit)]
public sealed class CommandGateBlockTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly PairedPhone _devices = new(live: true);

    private static JsonObject Config(string risk, string? node = "ask") => new()
    {
        ["command"] = new JsonArray("terraform", "apply", "tfplan"),
        ["cwd"] = "/work/infra",
        ["risk"] = risk,
        ["approvalNode"] = node,
    };

    private static Dictionary<string, JsonNode?> Answered(string by, string answer) => new(StringComparer.Ordinal) { ["ask.answeredBy"] = by, ["ask.answer"] = answer };

    private static Task<Result<BlockResult>> Run(RecordingCommands port, JsonObject config, Dictionary<string, JsonNode?>? values = null) =>
        new CommandGateBlock(port, _devices).Execute(BlockFakes.Context(config, values), Token).AsTask();

    [Fact]
    public async Task A_low_risk_command_runs_once_and_leaves_by_succeeded_with_its_output()
    {
        var port = new RecordingCommands(new CommandGateRun(0, "done", string.Empty));

        var result = await Run(port, Config("low", node: null));

        Assert.Equal(["succeeded"], result.Value.Taken, StringComparer.Ordinal);
        var ask = Assert.Single(port.Asks);
        Assert.Equal(["terraform", "apply", "tfplan"], ask.Command, StringComparer.Ordinal);
        Assert.Equal(("/work/infra", TimeSpan.FromMinutes(30)), (ask.Cwd, ask.Timeout));
        Assert.Equal("done", result.Value.Outputs["stdout"]!.GetValue<string>());
        Assert.True(result.Value.Outputs["executed"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData("human:cli", "succeeded")]
    [InlineData("human:mate", "refused")]
    [InlineData("session:mcp", "refused")]
    public async Task A_question_for_the_owner_only_is_no_approval_when_somebody_else_answered_it(string by, string branch)
    {
        var answered = Answered(by, "approve");
        answered["ask.humanOnly"] = true;

        var result = await Run(new RecordingCommands(new CommandGateRun(0, string.Empty, string.Empty)), Config("high"), answered);

        Assert.Equal([branch], result.Value.Taken, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_non_zero_exit_and_a_timeout_both_leave_by_failed()
    {
        var exit = await Run(new RecordingCommands(new CommandGateRun(2, string.Empty, "boom")), Config("low", node: null));
        var timeout = await Run(new RecordingCommands(new CommandGateRun(-1, string.Empty, string.Empty, TimedOut: true)), Config("low", node: null));

        Assert.Equal(["failed"], exit.Value.Taken, StringComparer.Ordinal);
        Assert.Equal(2, exit.Value.Outputs["exitCode"]!.GetValue<int>());
        Assert.Equal(["failed"], timeout.Value.Taken, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("human:cli")]
    [InlineData("remote:dev_0123456789abcdef0123456789abcdef")]   // the owner on a paired device
    public async Task A_high_risk_command_runs_after_the_owner_chose_approve(string by)
    {
        var port = new RecordingCommands(new CommandGateRun(0, string.Empty, string.Empty));

        var result = await Run(port, Config("high"), Answered(by, "approve"));

        Assert.Equal(["succeeded"], result.Value.Taken, StringComparer.Ordinal);
        _ = Assert.Single(port.Asks);
    }

    [Fact]
    public async Task The_run_names_the_device_that_approved()
    {
        var ended = await Run(new RecordingCommands(new CommandGateRun(0, string.Empty, string.Empty)), Config("high"), Answered(PairedPhone.Actor, "approve"));
        var failed = await Run(new RecordingCommands(new CommandGateRun(2, string.Empty, string.Empty)), Config("high"), Answered(PairedPhone.Actor, "approve"));

        Assert.Equal("approved from kitchen phone", ended.Value.Outputs["reason"]!.GetValue<string>());
        Assert.Equal("the command exited with code 2 (approved from kitchen phone)", failed.Value.Outputs["reason"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_yes_from_a_device_that_is_no_longer_paired_or_cant_be_checked_runs_nothing()
    {
        foreach (var devices in new[] { new PairedPhone(live: false), new PairedPhone(live: null) })
        {
            var port = new RecordingCommands(new CommandGateRun(0, string.Empty, string.Empty));

            var result = await new CommandGateBlock(port, devices).Execute(BlockFakes.Context(Config("high"), Answered(PairedPhone.Actor, "approve")), Token);

            Assert.Equal(["refused"], result.Value.Taken, StringComparer.Ordinal);
            Assert.Contains("paired", result.Value.Outputs["reason"]!.GetValue<string>(), StringComparison.Ordinal);
            Assert.Empty(port.Asks);
        }
    }

    [Theory]
    [InlineData("timeout", "approve")]
    [InlineData("remote:pairing", "approve")]   // a caller with no device yet
    [InlineData("remote:dev_", "approve")]
    [InlineData("remote:dev_0123456789abcdef0123456789abcdef", "reject")]
    [InlineData("human:cli", "reject")]
    public async Task A_high_risk_command_is_refused_and_not_run_without_a_human_approve(string by, string answer)
    {
        var port = new RecordingCommands(new CommandGateRun(0, string.Empty, string.Empty));

        var result = await Run(port, Config("high"), Answered(by, answer));

        Assert.Equal(["refused"], result.Value.Taken, StringComparer.Ordinal);
        Assert.Empty(port.Asks);
        Assert.False(result.Value.Outputs["executed"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_high_risk_command_with_no_answer_yet_or_no_approval_node_is_refused()
    {
        var port = new RecordingCommands(new CommandGateRun(0, string.Empty, string.Empty));

        var unanswered = await Run(port, Config("high"));
        var unnamed = await Run(port, Config("high", node: null), Answered("human:cli", "approve"));

        Assert.Equal(["refused"], unanswered.Value.Taken, StringComparer.Ordinal);
        Assert.Equal(["refused"], unnamed.Value.Taken, StringComparer.Ordinal);
        Assert.Empty(port.Asks);
    }

    [Theory]
    [InlineData("trigger")]
    [InlineData("item")]
    [InlineData("workflow")]
    public async Task A_payload_root_can_not_stand_in_for_the_ask_owner_step(string root)
    {
        var port = new RecordingCommands(new CommandGateRun(0, string.Empty, string.Empty));
        var values = new Dictionary<string, JsonNode?>(StringComparer.Ordinal) { [root + ".answeredBy"] = "human:x", [root + ".answer"] = "approve" };

        var result = await Run(port, Config("high", node: root), values);

        Assert.Equal(["refused"], result.Value.Taken, StringComparer.Ordinal);
        Assert.Empty(port.Asks);
        Assert.Contains(new CommandGateBlock(port, _devices).CheckConfig(Config("high", node: root)), static p => p.Field == "approvalNode");
    }

    [Fact]
    public async Task A_high_risk_command_inside_a_loop_is_refused_even_with_an_approve()
    {
        var port = new RecordingCommands(new CommandGateRun(0, string.Empty, string.Empty));
        var config = Config("high");
        var context = new BlockContext(WorkflowRunId.From("wf@1:1"), NodeId.From("n1"), config, (JsonObject)config.DeepClone(), reference => Answered("human:cli", "approve").GetValueOrDefault(reference)) { Item = 2 };

        var result = await new CommandGateBlock(port, _devices).Execute(context, Token);

        Assert.Equal(["refused"], result.Value.Taken, StringComparer.Ordinal);
        Assert.Empty(port.Asks);
    }

    [Fact]
    public async Task A_risk_that_is_not_the_literal_word_low_counts_as_high()
    {
        var port = new RecordingCommands(new CommandGateRun(0, string.Empty, string.Empty));
        var config = Config("high");
        var context = new BlockContext(WorkflowRunId.From("wf@1:1"), NodeId.From("n1"), Config("low"), config, _ => null);

        var result = await new CommandGateBlock(port, _devices).Execute(context, Token);

        Assert.Equal(["refused"], result.Value.Taken, StringComparer.Ordinal);
    }

    [Fact]
    public void Config_check_wants_a_literal_risk_and_an_approval_node_for_high()
    {
        var block = new CommandGateBlock(new RecordingCommands(new CommandGateRun(0, string.Empty, string.Empty)), _devices);

        Assert.Contains(block.CheckConfig(Config("high", node: null)), static p => p.Field == "approvalNode");
        Assert.Contains(block.CheckConfig(Config("{{trigger.risk}}")), static p => p.Field == "risk");
        Assert.Empty(block.CheckConfig(Config("high")));
    }

    [Fact]
    public async Task A_test_run_records_would_have_run_and_starts_no_process()
    {
        var live = new RecordingCommands(new CommandGateRun(1, string.Empty, "must not run"));
        var fenced = GraphFence.CommandGate(live);
        var lines = GraphTestRecorder.Begin();
        try
        {
            var result = await new CommandGateBlock(fenced, _devices).Execute(BlockFakes.Context(Config("high"), Answered("test", "approve")), Token);

            Assert.Equal(["succeeded"], result.Value.Taken, StringComparer.Ordinal);
            Assert.Empty(live.Asks);
            Assert.Equal(["would have run: terraform apply tfplan in /work/infra"], lines, StringComparer.Ordinal);
        }
        finally
        {
            GraphTestRecorder.End();
        }
    }

    [Fact]
    public async Task Outside_a_test_run_the_test_actor_does_not_approve()
    {
        var port = new RecordingCommands(new CommandGateRun(0, string.Empty, string.Empty));

        var result = await Run(port, Config("high"), Answered("test", "approve"));

        Assert.Equal(["refused"], result.Value.Taken, StringComparer.Ordinal);
        Assert.Empty(port.Asks);
    }

    [Fact]
    public void A_person_a_session_and_the_engine_start_a_workflow_with_a_command_gate()
    {
        GraphSpec spec = new(Version: 1, "Apply", Description: null, "unlimited", Resources: null, [new GraphNode(NodeId.From("go"), "command_gate", Title: null, Config("low", node: null), OnFailure: null)], []);

        Assert.Null(RunSkillStartGuard.Refusal(spec, CallerClass.Session, draft: false, static _ => false));
        Assert.NotNull(RunSkillStartGuard.Refusal(spec, CallerClass.Service, draft: false, static _ => false));
        Assert.Null(RunSkillStartGuard.Refusal(spec, CallerClass.Human, draft: false, static _ => false));
        Assert.Null(RunSkillStartGuard.Refusal(spec, caller: null, draft: false, static _ => false));
    }

    private sealed class RecordingCommands(CommandGateRun answer) : ICommandGatePort
    {
        public List<CommandGateAsk> Asks { get; } = [];

        public ValueTask<Result<CommandGateRun>> Run(CommandGateAsk ask, CancellationToken cancellationToken)
        {
            Asks.Add(ask);
            return ValueTask.FromResult<Result<CommandGateRun>>(answer);
        }
    }
}
