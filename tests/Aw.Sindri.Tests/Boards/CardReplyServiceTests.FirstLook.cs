using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Tests.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>When an ended agent no longer holds the card's seat, so a new agent of the card's own may start (issue 6752).</summary>
public sealed partial class CardReplyServiceTests
{
    [Theory]
    [InlineData("succeeded", true, false)]   // gone for good: still no other agent in its place
    [InlineData("failed", false, false)]   // its conversation can still be brought back
    [InlineData("running", true, false)]
    [InlineData("waiting", true, false)]
    public async Task A_steps_agent_holds_no_seat_once_its_run_is_over_and_it_cannot_go_on(string status, bool lost, bool starts)
    {
        var found = await Look(await StepCard(), lost, Run(StepRun, status), Step(_runLaunch, sequence: 1));

        Assert.Equal(starts, found is not null);
    }

    [Theory]
    [InlineData(SessionEndReason.Exit, true)]
    [InlineData(SessionEndReason.Lost, false)]   // no scan proves it gone
    public async Task A_newer_agent_that_cannot_be_resumed_is_replaced_only_once_it_has_really_ended(SessionEndReason end, bool starts)
    {
        var own = Ended(end) with { Target = AgentId.From("codex"), SessionId = null, Sequence = 2 };
        var card = (await new OneCard().Get(_card, Token)).Value!;

        var found = await Look(card, lost: false, Run(StepRun, "succeeded"), Step(_runLaunch, sequence: 1), own);

        Assert.Equal(starts, found is not null);
    }

    // why: a new agent would not have the step's settings, so a step's agent keeps the seat although nothing brings it back
    [Fact]
    public async Task A_steps_agent_that_can_never_be_resumed_keeps_the_seat()
    {
        var other = Step(_runLaunch, sequence: 1) with { Target = AgentId.From("codex") };

        var found = await Look(await StepCard(), lost: false, Run(StepRun, "succeeded"), other);

        Assert.Null(found);
    }

    private async Task<FirstStart?> Look(BoardCardDetail card, bool lost, params object[] rows)
    {
        var w = await World.Start(_home.Path);
        var found = await new CardFirstLook(new StepViews(rows), w.Ledger, w.Slice.Events, new CardAgentProof(w.Slice.Clock), UseKey.Picker(w.Slice.Profiles)).Look(card, lost, Token);
        Assert.True(found.IsSuccess, found.IsError ? found.Error.Message : null);
        return found.Value;
    }
}
