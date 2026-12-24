using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Xunit;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>The contract every <see cref="IMetaGatePort"/> honours (Boards M3, D12): a gated repo returns Passed/Failed with its team and merge sha, an ungated repo returns NoTeam with null team, an unknown profile repo returns GraphBlockFailed, and cancellation throws OperationCanceledException.</summary>
public abstract class MetaGatePortContract
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Creates the port under test with repo 'web' gated by team 'aw-dec16' (PR 42 passes check/gate/merge with sha '0123abc'; PR 99 fails check/gate) and repo 'api' in the profile with no team.</summary>
    /// <returns>The port.</returns>
    protected abstract IMetaGatePort CreateContractPort();

    [Fact]
    public async Task Contract_a_gated_repo_returns_passed_for_check_gate_and_merge_with_team_and_sha()
    {
        var port = CreateContractPort();

        var check = await port.Run(new MetaGateAsk(WorkflowRunId.From("wf@1:1"), "web", 42, MetaGateAction.Check, Team: null), Token);
        var gate = await port.Run(new MetaGateAsk(WorkflowRunId.From("wf@1:1"), "web", 42, MetaGateAction.Gate, Team: null), Token);
        var merge = await port.Run(new MetaGateAsk(WorkflowRunId.From("wf@1:1"), "web", 42, MetaGateAction.Merge, Team: null), Token);

        Expect.True(check.IsSuccess);
        Expect.Equal(MetaGateOutcome.Passed, check.Value.Outcome);
        Expect.Equal("aw-dec16", check.Value.Team);
        Expect.True(gate.IsSuccess);
        Expect.Equal(MetaGateOutcome.Passed, gate.Value.Outcome);
        Expect.Equal("aw-dec16", gate.Value.Team);
        Expect.True(merge.IsSuccess);
        Expect.Equal(MetaGateOutcome.Passed, merge.Value.Outcome);
        Expect.Equal("0123abc", merge.Value.Sha);
    }

    [Fact]
    public async Task Contract_a_red_gate_or_unready_check_returns_failed_not_an_error()
    {
        var port = CreateContractPort();

        var check = await port.Run(new MetaGateAsk(WorkflowRunId.From("wf@1:1"), "web", 99, MetaGateAction.Check, Team: null), Token);
        var gate = await port.Run(new MetaGateAsk(WorkflowRunId.From("wf@1:1"), "web", 99, MetaGateAction.Gate, Team: null), Token);

        Expect.True(check.IsSuccess);
        Expect.Equal(MetaGateOutcome.Failed, check.Value.Outcome);
        Expect.True(gate.IsSuccess);
        Expect.Equal(MetaGateOutcome.Failed, gate.Value.Outcome);
    }

    [Fact]
    public async Task Contract_an_ungated_profile_repo_returns_no_team_with_null_team()
    {
        var port = CreateContractPort();

        var verdict = await port.Run(new MetaGateAsk(WorkflowRunId.From("wf@1:1"), "api", 42, MetaGateAction.Gate, Team: null), Token);

        Expect.True(verdict.IsSuccess);
        Expect.Equal(MetaGateOutcome.NoTeam, verdict.Value.Outcome);
        Expect.True(verdict.Value.Team is null);
    }

    [Fact]
    public async Task Contract_a_repo_outside_the_profile_returns_graph_block_failed()
    {
        var port = CreateContractPort();

        var result = await port.Run(new MetaGateAsk(WorkflowRunId.From("wf@1:1"), "mobile", 42, MetaGateAction.Gate, Team: null), Token);

        Expect.True(result.IsError);
        Expect.Equal(SindriErrors.GraphBlockFailed.Code, result.Error.Code);
    }

    [Fact]
    public async Task Contract_cancellation_throws_OperationCanceledException()
    {
        var port = CreateContractPort();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var cancelled = false;
        try
        {
            _ = await port.Run(new MetaGateAsk(WorkflowRunId.From("wf@1:1"), "web", 42, MetaGateAction.Gate, Team: null), cts.Token);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }

        Expect.True(cancelled);
    }
}
