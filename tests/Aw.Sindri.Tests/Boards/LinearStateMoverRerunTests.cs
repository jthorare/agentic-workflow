using Aw.Context.Core.Linear;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// A 'linear_move_state' step runs once per run, so its retry is a re-run (boards spec REQ-10): it doesn't move an issue twice, and it doesn't undo what a person did after the earlier attempt,
/// also when Sindri already synced that change.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinearStateMoverRerunTests
{
    [Fact]
    public async Task A_rerun_of_a_move_that_worked_sends_nothing_again()
    {
        var rig = await LinearStateRig.Start();
        var card = await rig.Card();
        var first = await rig.RunFor(card);
        _ = (await rig.Step(first, "In Review")).Value;

        var again = await rig.Step(await rig.Rerun(first, card, 2), "In Review");

        Assert.False(again.Value.Outputs["moved"]?.GetValue<bool>());
        Assert.Equal(1, rig.Sent);
    }

    /// <summary>Sindri's stored copy already says Done, so only what the earlier attempt saw tells the person's change from an old state.</summary>
    [Fact]
    public async Task A_rerun_does_not_overwrite_a_persons_later_change_that_sindri_synced()
    {
        var rig = await LinearStateRig.Start();
        var card = await rig.Card();
        var first = await rig.RunFor(card);
        _ = (await rig.Step(first, "In Review")).Value;
        rig.ChangedInLinear(LinearStateRig.Done);
        rig.Synced(LinearStateRig.Done);

        var refused = await rig.Step(await rig.Rerun(first, card, 2), "In Review");

        Assert.Equal(SindriErrors.GraphBlockFailed.Code, refused.Error.Code);
        Assert.Contains("ENG-12 is in 'Done' in Linear, not in 'In Review'", refused.Error.Message, StringComparison.Ordinal);
        Assert.Equal((LinearStateRig.Done, 1), (rig.InLinear, rig.Sent));
    }

    /// <summary>The refusal named Done, so re-running it is the owner's answer to that.</summary>
    [Fact]
    public async Task A_rerun_after_a_conflict_moves_the_issue_from_the_state_the_conflict_named()
    {
        var rig = await LinearStateRig.Start();
        var card = await rig.Card();
        rig.ChangedInLinear(LinearStateRig.Done);
        var first = await rig.RunFor(card);
        var refused = await rig.Step(first, "In Review");

        var again = await rig.Step(await rig.Rerun(first, card, 2), "In Review");

        Assert.True(refused.IsError);
        Assert.True(again.Value.Outputs["moved"]?.GetValue<bool>());
        Assert.Equal((LinearStateRig.Review, 1), (rig.InLinear, rig.Sent));
    }

    [Fact]
    public async Task A_rerun_after_no_answer_finds_the_move_that_landed_and_sends_nothing()
    {
        var rig = await LinearStateRig.Start();
        var card = await rig.Card();
        var first = await rig.RunFor(card);
        rig.Writes.Next(new LinearWriteUnknown());
        var unknown = await rig.Step(first, "In Review");
        rig.ChangedInLinear(LinearStateRig.Review);   // the write had landed

        var again = await rig.Step(await rig.Rerun(first, card, 2), "In Review");

        Assert.Equal("SND-LINEAR-011", unknown.Error.Code);
        Assert.False(again.Value.Outputs["moved"]?.GetValue<bool>());
        Assert.Equal(1, rig.Sent);
    }

    /// <summary>The second attempt ended before the step, so the third still compares with what the first one saw.</summary>
    [Fact]
    public async Task A_rerun_of_a_rerun_that_never_got_to_the_step_compares_with_the_attempt_before_it()
    {
        var rig = await LinearStateRig.Start();
        var card = await rig.Card();
        var first = await rig.RunFor(card);
        _ = (await rig.Step(first, "In Review")).Value;
        rig.ChangedInLinear(LinearStateRig.Done);
        rig.Synced(LinearStateRig.Done);
        var second = await rig.Rerun(first, card, 2);   // no row: it ended before the step

        var refused = await rig.Step(await rig.Rerun(second, card, 3), "In Review");

        Assert.Equal(SindriErrors.GraphBlockFailed.Code, refused.Error.Code);
        Assert.Equal((LinearStateRig.Done, 1), (rig.InLinear, rig.Sent));
    }
}
