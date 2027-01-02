using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>An agent that one press brought back and that ends before it took its message (issue 7063).</summary>
public sealed partial class CardReplyServiceTests
{
    [Theory]
    [InlineData(null)]   // Sindri's own stop, as by the button on the card
    [InlineData(0)]      // the person left the agent in its terminal
    [InlineData(143)]
    public async Task An_agent_that_a_person_ends_right_after_it_was_brought_back_stays_ended(int? exitCode)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var closed = Ended(SessionEndReason.Exit);
        var views = new Launches(closed with { Ended = new LaunchEnd(SessionEndReason.Exit, 0, w.Slice.Clock.GetUtcNow()) { TerminalClosed = true } });
        var request = EndedAgentCards.Request(_launch);
        _ = await w.Wakes.Add(new NewCardWake(_card, request, "h", Line, TogetherPace.Source) { Launch = _launch.Value }, Token);
        var delivery = Delivery(w, views);
        Assert.True((await delivery.Pass(Token)).IsSuccess);
        var back = Assert.Single(await Requests(w));

        views.Rows.Add(closed with { Id = back.Launch, Mode = LaunchMode.Resume, Resumes = _launch, Ended = new LaunchEnd(SessionEndReason.Exit, exitCode, w.Slice.Clock.GetUtcNow()), Sequence = 2 });
        for (var pass = 0; pass < 4; pass++)
        {
            w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
            Assert.True((await delivery.Pass(Token)).IsSuccess);
        }

        _ = Assert.Single(await Requests(w));
        var kept = (await w.Wakes.Find(request, Token)).Value;
        Assert.Equal((CardWakeState.Cancelled, "The agent ended before it took the message, so it stays ended."), (kept?.State, kept?.Dropped));
    }
}
