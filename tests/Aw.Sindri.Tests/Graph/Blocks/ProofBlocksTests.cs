using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>'proof_evaluate' and 'board_card_merge' as steps: the branch they leave by, what they refuse, and that a test run changes nothing.</summary>
[Lane(TestLane.Unit)]
public sealed class ProofBlocksTests
{
    private static readonly string _head = new('a', 40);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true, false, "proven")]
    [InlineData(true, true, "needs_subjective")]
    [InlineData(false, false, "unproven")]
    public async Task The_proof_decides_the_branch(bool proven, bool look, string branch)
    {
        var port = new Proofs(new ProofGateReading(_head, proven, look, "why", new ProofOutcome("Size", "KB", "65.8", "9.4", "-86%", "pack.json", ProofOutcomeKind.Objective)));

        var result = (await new ProofEvaluateBlock(port).Execute(BlockFakes.Context(new JsonObject { ["cardId"] = "crd-a", ["head"] = _head, ["run"] = true }), Token)).Value;

        Assert.Equal([branch], result.Taken, StringComparer.Ordinal);
        Assert.Equal(("65.8", "9.4"), (result.Outputs["before"]!.GetValue<string>(), result.Outputs["after"]!.GetValue<string>()));
        Assert.Equal((_head, true), Assert.Single(port.Asked));
    }

    [Theory]
    [InlineData(ProofFailureKind.ToolError, true, "tool_error")]
    [InlineData(ProofFailureKind.ToolError, false, "unproven")]
    [InlineData(ProofFailureKind.AssertionFailed, true, "unproven")]
    [InlineData(ProofFailureKind.MissingProof, true, "unproven")]
    public async Task A_broken_command_has_a_branch_of_its_own_only_where_the_step_asks_for_it(ProofFailureKind kind, bool split, string branch)
    {
        var block = new ProofEvaluateBlock(new Proofs(new ProofGateReading(_head, Proven: false, NeedsSubjective: false, "why") { FailureKind = kind, ExitCode = 127, StderrTail = "gone" }));
        var config = new JsonObject { ["cardId"] = "crd-a", ["run"] = true, ["toolErrorBranch"] = split };

        var result = (await block.Execute(BlockFakes.Context(config), Token)).Value;

        Assert.Equal([branch], result.Taken, StringComparer.Ordinal);
        Assert.Contains(branch, block.OutputsFor(config).BranchNames, StringComparer.Ordinal);
        Assert.Equal((ProofFailures.Name(kind), 127, "gone"), (result.Outputs["failureKind"]!.GetValue<string>(), result.Outputs["exitCode"]!.GetValue<int>(), result.Outputs["stderrTail"]!.GetValue<string>()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("main")]
    public async Task A_head_that_is_no_commit_fails_the_step_and_never_means_the_live_head(string head)
    {
        var port = new Proofs(new ProofGateReading(_head, Proven: true, NeedsSubjective: false, "why"));
        var merges = new Merges();

        var read = await new ProofEvaluateBlock(port).Execute(BlockFakes.Context(new JsonObject { ["cardId"] = "crd-a", ["head"] = head }), Token);
        var merged = await new BoardCardMergeBlock(merges).Execute(BlockFakes.Context(new JsonObject { ["cardId"] = "crd-a", ["head"] = head }), Token);

        Assert.True(read.IsError && merged.IsError);
        Assert.Empty(port.Asked);
        Assert.Empty(merges.Asked);
    }

    [Fact]
    public async Task An_approval_step_given_as_a_reference_never_turns_into_an_automatic_merge()
    {
        var merges = new Merges();
        var block = new BoardCardMergeBlock(merges);
        var config = new JsonObject { ["cardId"] = "crd-a", ["head"] = _head, ["approvalNode"] = "{{trigger.payload.node}}" };

        Assert.Contains(block.CheckConfig(config), static p => p.Field == "approvalNode");
        Assert.True((await block.Execute(BlockFakes.Context(config), Token)).IsError);
        Assert.Empty(merges.Asked);
    }

    [Fact]
    public async Task A_test_run_merges_nothing_and_runs_no_proof_command()
    {
        var port = new Proofs(new ProofGateReading(_head, Proven: false, NeedsSubjective: false, "why"));
        var merges = new Merges();
        var lines = GraphTestRecorder.Begin();
        try
        {
            _ = (await new BoardCardMergeBlock(GraphFence.BoardMerge(merges)).Execute(BlockFakes.Context(new JsonObject { ["cardId"] = "crd-a", ["head"] = _head }), Token)).Value;
            _ = (await new ProofEvaluateBlock(GraphFence.ProofGate(port)).Execute(BlockFakes.Context(new JsonObject { ["cardId"] = "crd-a", ["head"] = _head, ["run"] = true }), Token)).Value;
        }
        finally
        {
            GraphTestRecorder.End();
        }

        Assert.Empty(merges.Asked);
        Assert.Empty(port.Asked);
        Assert.Equal([$"would have: merge card 'crd-a' at {_head}", "would have: run the board's proof command for 'crd-a'"], lines, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("board_card_merge", "{}", true)]
    [InlineData("board_card_link", """{"kind":"evidence","reference":"Reviewed-SHA:{{pin.head}}@run"}""", true)]
    [InlineData("board_card_link", """{"kind":"evidence","reference":"{{build.url}}"}""", false)]
    public void Only_the_owner_turns_on_a_workflow_that_merges_or_vouches_for_a_commit(string type, string config, bool owners)
    {
        var spec = new GraphSpec(Version: 1, Name: "w", Description: null, Concurrency: null, Resources: null, Nodes: [new GraphNode(NodeId.From("step"), type, Title: null, JsonNode.Parse(config)!.AsObject())], Edges: []);

        Assert.Equal(owners, Refused(A.Caller().Session(), spec));
        Assert.Equal(owners, Refused(A.Caller().Mate(), spec));
        Assert.False(Refused(A.Caller().Human(), spec));
    }

    private static bool Refused(CallerContextBuilder caller, GraphSpec spec) => string.Equals(OwnerOnlySteps.Refusal(new FixedCallerContextAccessor(caller.Build()), spec, "turning on")?.Code, "SND-AUTH-002", StringComparison.Ordinal);

    private sealed class Proofs(ProofGateReading reading) : IProofGatePort
    {
        public List<(string? Head, bool Run)> Asked { get; } = [];

        public ValueTask<Result<ProofGateReading>> Evaluate(BoardCardId card, string? head, bool run, CancellationToken cancellationToken)
        {
            Asked.Add((head, run));
            return ValueTask.FromResult<Result<ProofGateReading>>(reading);
        }
    }

    private sealed class Merges : IBoardMergePort
    {
        public List<BoardCardToMerge> Asked { get; } = [];

        public ValueTask<Result<BoardCardMergedResult>> Merge(BoardCardToMerge merge, CancellationToken cancellationToken)
        {
            Asked.Add(merge);
            return ValueTask.FromResult<Result<BoardCardMergedResult>>(new BoardCardMergedResult(Merged: true, "acme/api#1", merge.Head, "human:cli", string.Empty));
        }
    }
}
