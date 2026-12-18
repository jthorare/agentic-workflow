using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Xunit;

namespace Aw.Sindri.Testing.Boards;

/// <summary>
/// The contract every <see cref="ILinearStatePort"/> honours (boards spec REQ-9, REQ-10). The issue is ENG-12, 'In Progress' in Linear and in Sindri's copy; its team has Todo, In Progress, In Review
/// and Done. Every refusal sends nothing.
/// </summary>
public abstract class LinearStatePortContract
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Gets the name of the state the issue has in Linear.</summary>
    protected abstract string InLinear { get; }

    /// <summary>Gets how many changes were sent to Linear.</summary>
    protected abstract int Sent { get; }

    /// <summary>A fresh port over the issue.</summary>
    /// <returns>The port.</returns>
    protected abstract ValueTask<ILinearStatePort> Create();

    /// <summary>Records a run bound to the issue's card.</summary>
    /// <param name="handsOff">Whether the card is hands-off.</param>
    /// <returns>The run.</returns>
    protected abstract ValueTask<WorkflowRunId> Bound(bool handsOff);

    /// <summary>Records a run whose trigger names no card.</summary>
    /// <returns>The run.</returns>
    protected abstract ValueTask<WorkflowRunId> Unbound();

    /// <summary>A person moves the issue in Linear; Sindri has not synced it.</summary>
    /// <param name="state">The new state's name.</param>
    protected abstract void ChangedInLinear(string state);

    /// <summary>The move: one change is sent and the answer names the issue, the state and what was seen.</summary>
    /// <param name="asked">The name asked for: an exact name, or one that differs in case.</param>
    /// <returns>The test.</returns>
    [Theory]
    [InlineData("In Review")]
    [InlineData("in review")]
    public async Task An_issue_moves_to_the_named_state_with_one_change(string asked)
    {
        var port = await Create();

        var moved = await port.Move(Step(await Bound(handsOff: false), asked), Token);

        Expect.True(moved.IsSuccess, moved.IsError ? moved.Error.ToString() : "moved");
        Expect.Equal(("ENG-12", "In Review", true), (moved.Value.Issue, moved.Value.State, moved.Value.Moved));
        Expect.True(moved.Value.SeenState.Length > 0);
        Expect.Equal(("In Review", 1), (InLinear, Sent));
    }

    /// <summary>An issue already there is a success with nothing sent.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task An_issue_already_in_the_state_succeeds_and_sends_nothing()
    {
        var port = await Create();

        var moved = await port.Move(Step(await Bound(handsOff: false), "In Progress"), Token);

        Expect.True(moved.IsSuccess);
        Expect.True(!moved.Value.Moved);
        Expect.Equal(("In Progress", 0), (InLinear, Sent));
    }

    /// <summary>A name the team doesn't have fails the step and says which names it has.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task An_unknown_state_is_snd_graph_102_and_names_the_states_there_are()
    {
        var port = await Create();

        var refused = await port.Move(Step(await Bound(handsOff: false), "Shipped"), Token);

        Expect.True(refused.IsError);
        Expect.Equal(SindriErrors.GraphBlockFailed.Code, refused.Error.Code);
        Expect.True(refused.Error.Message.Contains("'Todo', 'In Progress', 'In Review', 'Done'", StringComparison.Ordinal), refused.Error.Message);
        Expect.Equal(0, Sent);
    }

    /// <summary>A person's change Sindri didn't see yet is not overwritten; the error carries the state the issue is in now.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_state_changed_in_linear_meanwhile_is_a_conflict_and_sends_nothing()
    {
        var port = await Create();
        ChangedInLinear("Done");

        var refused = await port.Move(Step(await Bound(handsOff: false), "In Review"), Token);

        Expect.True(refused.IsError);
        Expect.Equal(SindriErrors.GraphBlockFailed.Code, refused.Error.Code);
        Expect.True(refused.Error.Message.Contains("'Done'", StringComparison.Ordinal), refused.Error.Message);
        Expect.Sequence([LinearStateMoved.IssueField, LinearStateMoved.SeenField], (refused.Error.Extensions ?? ErrorExtensions.Empty).Select(static m => m.Key));
        Expect.Equal(("Done", 0), (InLinear, Sent));
    }

    /// <summary>NoAutoMoveWhenHandsOff: a hands-off card's issue is never moved by a run.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_hands_off_card_refuses_the_move_with_snd_board_003_and_sends_nothing()
    {
        var port = await Create();

        var refused = await port.Move(Step(await Bound(handsOff: true), "In Review"), Token);

        Expect.True(refused.IsError);
        Expect.Equal(SindriErrors.CardHandsOff.Code, refused.Error.Code);
        Expect.Equal(("In Progress", 0), (InLinear, Sent));
    }

    /// <summary>With no card there is no hands-off flag to check, so nothing is moved.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_run_bound_to_no_card_is_refused_and_sends_nothing()
    {
        var port = await Create();

        var refused = await port.Move(Step(await Unbound(), "In Review"), Token);

        Expect.True(refused.IsError);
        Expect.Equal(SindriErrors.GraphBlockFailed.Code, refused.Error.Code);
        Expect.True(refused.Error.Message.Contains("bound to no board card", StringComparison.Ordinal), refused.Error.Message);
        Expect.Equal(0, Sent);
    }

    private static LinearStateMove Step(WorkflowRunId run, string state) => new(run, NodeId.From("move"), Item: 0, state);
}
