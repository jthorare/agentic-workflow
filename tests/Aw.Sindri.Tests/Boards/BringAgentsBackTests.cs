using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>One press brings back the agents that ended together and were at work, and nobody else (issue 7063).</summary>
[Lane(TestLane.Unit)]
public sealed class BringAgentsBackTests
{
    private readonly InMemorySessionSnapshot _snapshot = new();
    private readonly FakeOpenPrIndex _pulls = new();
    private readonly NoWakes _wakes = new();
    private BoardCardsHarness _h = null!;
    private int _count;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // a card with an agent that ran
    private async Task<(BoardCardId Card, LaunchId Launch)> Agent(string agent = "claude-code", string column = "In Progress", string? pr = null)
    {
        _h ??= await BoardCardsHarness.Start();
        var number = (++_count).ToString("x32", CultureInfo.InvariantCulture);
        var (card, launch, item) = (BoardCardId.From("crd-" + number), LaunchId.From("LCH-" + number), ItemId.From("ITM-" + number));
        await _h.Record(EventTypes.BoardCardAdded, new BoardCardAdded(card, BoardCardsHarness.Work, column, "Card " + number, IssueKey: null, pr), "added:" + number);
        await _h.Boards.CatchUp();
        _ = (await _h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Session, agent + "/" + LaunchSessionName.For(launch)), Token)).Value;
        await Started(launch, item, agent);
        return (card, launch);
    }

    private async Task Started(LaunchId launch, ItemId item, string agent = "claude-code")
    {
        await _h.Record(EventTypes.ItemOpenRequested, new ItemOpenRequested(launch, item, LaunchMode.Open, AgentId.From(agent), "click"), "asked:" + launch.Value);
        await _h.Record(
            EventTypes.LaunchStarted,
            new LaunchStarted(launch, item, LaunchMode.Open, AgentId.From(agent), SessionId.From("conversation-" + launch.Value), "tab",
                new LaunchViewer("none", Label: null, ViewerOutcomeKind.Skipped, Code: null, Detail: null), ["tmux"], CatalogSource.Builtin, "sha256:" + new string('a', 64)),
            "started:" + launch.Value);
    }

    private async Task End(LaunchId launch, SessionEndReason reason = SessionEndReason.Exit, bool closed = true)
    {
        await _h.Record(EventTypes.SessionEnded, new SessionEnded(launch, reason, 0) { TerminalClosed = closed }, "ended:" + launch.Value);
        await _h.Boards.CatchUp();
        _snapshot.Publish(new SessionSnapshot([], [], [], _h.Boards.Slice.Clock.GetUtcNow()));
    }

    private EndedAgentCards Cards()
    {
        var views = _h.Boards.Views.Views;
        var clock = _h.Boards.Slice.Clock;
        var proof = new CardAgentProof(clock, _snapshot, new FakeTranscripts(), new AgentCatalog([AgentEntries.ClaudeCode, AgentEntries.Codex]), new FakeLaunchFiles(), views);
        return new EndedAgentCards(views, new CardEndedAgents(proof, new CardRunIndex(), new SilentLaunches(), _wakes), new BoardPullReads(new FakeReviewFacts(), _pulls), _wakes, _snapshot, clock);
    }

    private async Task<GetEndedAgentsResponse> Read()
    {
        var read = await new GetEndedAgentsService(Cards()).Handle(new GetEndedAgentsRequest(), Token);
        return read.IsError ? throw new InvalidOperationException(read.Error.ToString()) : read.Value;
    }

    private async Task<Result<BringAgentsBackResponse>> Press(DateTimeOffset at)
    {
        using var human = _h.Boards.Human();
        return await new BringAgentsBackService(Cards(), _wakes, _h.Boards.Slice.Callers).Handle(new BringAgentsBackRequest(at), Token);
    }

    [Fact]
    public async Task One_press_keeps_one_message_for_each_agent_that_was_at_work()
    {
        var (first, second) = (await Agent(), await Agent());
        await End(first.Launch);
        await End(second.Launch);

        var line = await Read();
        Assert.Equal((2, true), (line.Ended, line.TerminalsClosed));
        Assert.Equal([first.Card, second.Card], line.Cards.OrderBy(static c => c.Value, StringComparer.Ordinal));

        var back = await Press(line.At!.Value);   // why: a line with agents names its time
        Assert.Equal(2, back.Value.Cards.Count);
        Assert.Equal([first.Launch.Value, second.Launch.Value], _wakes.Added.Select(static w => w.Launch).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.All(_wakes.Added, static w => Assert.Equal(
            ("together", "You and 1 other agent ended at 2026-01-01 00:00 UTC because your terminals were closed, so look at the state of your work before you go on with it."), (w.Source, w.Payload)));

        var asked = await Read();
        Assert.Equal((2, 2, 0, 0), (asked.Ended, asked.Coming, asked.Back, asked.Cards.Count));
        Assert.Empty((await Press(line.At.Value)).Value.Cards);
        Assert.Equal(2, _wakes.Added.Count);
    }

    [Fact]
    public async Task Agents_that_were_done_and_agents_of_merged_or_finished_cards_stay_ended()
    {
        var atWork = await Agent();
        var ended = await Agent();
        var merged = await Agent(pr: "acme/app#7");
        var finished = await Agent(column: "Done");
        var codex = await Agent(agent: "codex");
        _ = _pulls.Answer(("acme/app#7", true));
        await End(ended.Launch, closed: false);   // a person ended it in its terminal
        foreach (var launch in new[] { atWork.Launch, merged.Launch, finished.Launch, codex.Launch })
        {
            await End(launch);
        }

        var line = await Read();

        Assert.Equal((4, atWork.Card), (line.Ended, Assert.Single(line.Cards)));
        Assert.Equal(["2 were on finished cards", "1 comes back only with Resume on its card"], line.Staying);
    }

    // what became of the first agent's message, and what the line says then
    [Theory]
    [InlineData(CardWakeState.Delivered, 0, 1, 1, 0, 0)]
    [InlineData(CardWakeState.Dispatched, 0, 2, 0, 0, 0)]
    [InlineData(CardWakeState.Uncertain, 0, 1, 0, 1, 0)]
    [InlineData(CardWakeState.Waiting, CardWake.MaxTries, 1, 0, 1, 0)]
    [InlineData(CardWakeState.Cancelled, 0, 1, 0, 0, 1)]
    public async Task After_the_press_the_line_says_who_is_back_and_who_is_not(CardWakeState state, int tries, int coming, int back, int failed, int staying)
    {
        var (first, second) = (await Agent(), await Agent());
        await End(first.Launch);
        await End(second.Launch);
        _ = await Press((await Read()).At!.Value);   // why: a line with agents names its time
        var kept = _wakes.Added.Single(w => w.Card == first.Card);
        _wakes.Lines.Add(new CardWake(kept.Card, kept.Request, kept.Hash, kept.Payload, state) { Tries = tries });

        var line = await Read();

        Assert.Equal((coming, back, failed, staying), (line.Coming, line.Back, line.Failed.Count, line.Staying.Count));
        Assert.All(line.Failed, static said => Assert.StartsWith("\u201cCard ", said, StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_agent_whose_message_Sindri_gave_up_did_not_come_back_and_the_line_says_why()
    {
        var (dropped, _) = await PressedForTwo();
        Became(dropped, CardWakeState.Cancelled, "The agent ended three times before it took the message.");

        var line = await Read();

        Assert.EndsWith("did not come back. The agent ended three times before it took the message.", Assert.Single(line.Failed), StringComparison.Ordinal);
        Assert.Empty(line.Staying);
    }

    [Fact]
    public async Task The_line_stays_for_an_agent_that_did_not_come_back_also_when_nothing_else_is_left_and_a_day_is_over()
    {
        var (dropped, other) = await PressedForTwo();
        Became(other, CardWakeState.Delivered);
        Became(dropped, CardWakeState.Cancelled, "This card names no repo.");
        var line = await Read();
        Assert.Equal((2, 1), (line.Ended, line.Failed.Count));

        _h.Boards.Slice.Clock.Advance(TimeSpan.FromDays(3));

        line = await Read();
        Assert.Equal((2, 1), (line.Ended, line.Failed.Count));
    }

    [Fact]
    public async Task The_line_goes_when_a_person_brought_that_agent_back_on_its_card()
    {
        var (dropped, other) = await PressedForTwo();
        Became(other, CardWakeState.Delivered);
        Became(dropped, CardWakeState.Cancelled, "This card names no repo.");

        var launch = LaunchId.From("LCH-" + new string('b', 32));
        await Started(launch, ItemId.From("ITM-" + new string('b', 32)));
        _ = (await _h.Cards().Link(new BoardCardLinking(dropped, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(launch)), Token)).Value;
        await _h.Boards.CatchUp();

        Assert.Equal(0, (await Read()).Ended);
    }

    [Fact]
    public async Task The_line_goes_when_a_person_took_the_last_message_back()
    {
        var (taken, other) = await PressedForTwo();
        Became(other, CardWakeState.Delivered);
        Became(taken, CardWakeState.Cancelled);

        Assert.Equal(0, (await Read()).Ended);
    }

    private async Task<(BoardCardId First, BoardCardId Second)> PressedForTwo()
    {
        var (first, second) = (await Agent(), await Agent());
        await End(first.Launch);
        await End(second.Launch);
        _ = await Press((await Read()).At!.Value);   // why: a line with agents names its time
        return (first.Card, second.Card);
    }

    private void Became(BoardCardId card, CardWakeState state, string? dropped = null)
    {
        var kept = _wakes.Added.Single(w => w.Card == card);
        _wakes.Lines.Add(new CardWake(kept.Card, kept.Request, kept.Hash, kept.Payload, state) { Dropped = dropped });
    }

    [Fact]
    public async Task A_line_with_nobody_for_the_button_still_says_why_they_stay()
    {
        var (first, second) = (await Agent(agent: "codex"), await Agent(agent: "codex"));
        await End(first.Launch);
        await End(second.Launch);

        var line = await Read();

        Assert.Equal((2, 0, "2 come back only with Resume on their cards"), (line.Ended, line.Cards.Count, Assert.Single(line.Staying)));
    }

    [Fact]
    public async Task An_agent_whose_card_has_a_waiting_message_comes_back_for_that_one()
    {
        var (first, second) = (await Agent(), await Agent());
        await End(first.Launch);
        await End(second.Launch);
        _wakes.Waiting.Add(new CardWake(first.Card, "other", "hash", "Go on", CardWakeState.Waiting));

        var line = await Read();

        Assert.Equal(0, line.Ended);   // why: the fake answers every card with this message, so nobody is left for the button and no person is needed
    }

    [Fact]
    public async Task Agents_lost_with_the_computer_give_the_same_line()
    {
        var (first, second) = (await Agent(), await Agent());
        await End(first.Launch, SessionEndReason.Lost, closed: false);
        await End(second.Launch, SessionEndReason.Lost, closed: false);

        var line = await Read();

        Assert.Equal((2, false, 2), (line.Ended, line.TerminalsClosed, line.Cards.Count));
    }

    [Fact]
    public async Task An_agent_session_cannot_press()
    {
        var (first, second) = (await Agent(), await Agent());
        await End(first.Launch);
        await End(second.Launch);
        var at = (await Read()).At!.Value;   // why: a line with agents names its time
        using var session = _h.Boards.Slice.Callers.Enter(A.Caller().Session().Build());

        var refused = await new BringAgentsBackService(Cards(), _wakes, _h.Boards.Slice.Callers).Handle(new BringAgentsBackRequest(at), Token);

        Assert.Equal("SND-AUTH-002", refused.Error.Code);
        Assert.Empty(_wakes.Added);
    }
}
