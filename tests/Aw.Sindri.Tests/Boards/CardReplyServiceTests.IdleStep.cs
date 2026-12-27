using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A step doesn't wait for a message that nothing can type, and the message stays for the card's own agent.</summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    public async Task A_step_does_not_wait_for_a_message_to_an_agent_that_ended_idle()
    {
        var (w, first, asked) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher());
        await w.Keep(Second, asked.Launch);
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Idle) with { Id = asked.Launch, Item = asked.Item });
        first.Scan(there: null);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        var claimed = await seat.Claim();

        Assert.Null(claimed);
    }

    [Fact]
    public async Task The_message_the_step_passed_over_stays_for_the_cards_own_agent()
    {
        var (w, first, asked) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher());
        await w.Keep(Second, asked.Launch);
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Idle) with { Id = asked.Launch, Item = asked.Item });
        first.Scan(there: null);
        Assert.Null(await seat.Claim());

        first.Views.Launches.Add(OfStep(Ended(SessionEndReason.Exit) with { Ended = null, SessionId = SessionId.From(Third) }));
        _ = w.Files.Reporting.Add(_step);
        w.Files.EndTurn(_step, w.Slice.Clock.GetUtcNow());
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        var whileTheStepRuns = (w.Terminal.Sent.Count, (await w.Wakes.Find(Second, Token)).Value!.State);

        // the step's agent is gone and the run with it: the card offers no Resume, for its own agent is not proven over
        _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(_step)), Token);
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Idle) with { Id = asked.Launch, Item = asked.Item });
        first.Views.Launches.Add(OfStep(Ended(SessionEndReason.Exit) with { SessionId = SessionId.From(Third) }) with { Sequence = 2 });
        var last = CardAgentResume.Last(first.Views.Launches, CardSessionLinks.Of((await first.Cards.Get(_card, Token)).Value!), first.Proof)!;
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        var afterTheRun = (last.Id, CardAgentResume.Proven(last, first.Proof)!.Gone, (await w.Wakes.Find(Second, Token)).Value!.State);

        first.Views.Launches.Clear();
        first.Views.Launches.Add(Running(asked));
        Rest(w, first, asked.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal((0, CardWakeState.Waiting), whileTheStepRuns);
        Assert.Equal((asked.Launch, null, CardWakeState.Waiting), afterTheRun);
        Assert.Equal([Line], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_step_waits_while_a_message_is_being_typed()
    {
        var (w, first, asked) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher());
        await w.Keep(Second, asked.Launch);
        Assert.NotNull((await w.Wakes.Take(_card, ownerOnly: false, Token)).Value);
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Idle) with { Id = asked.Launch, Item = asked.Item });
        first.Scan(there: null);

        var claimed = await seat.Claim();

        Assert.Equal(CardWaits.Text, claimed);
    }
}
