using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.TerminalDelivery;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Mate;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What becomes of a message that Sindri typed and could not prove (issue 7124): the agent's own conversation says whether it arrived.</summary>
public sealed partial class CardReplyServiceTests
{
    private const string Talk = "33333333-3333-4333-8333-333333333333";
    private const string LongLine = "The review of your pull request is done, read its two open threads";
    private const string NotReady = "Open the terminal, the agent isn't ready. Your message waits.";

    [Fact]
    public async Task A_resumed_agent_gets_its_message_only_after_it_has_drawn_its_box()
    {
        var (w, _) = await Talking();
        w.Terminal.Drawn = false;
        w.EndTurn();

        await Pass(w);
        Assert.Empty(w.Terminal.Sent);
        Assert.Equal((CardWakeState.Waiting, 0), await Fate(w));

        w.Terminal.Drawn = true;
        await Pass(w, seconds: 4);

        Assert.Equal([Line], w.Terminal.Sent);
        Assert.Equal((CardWakeState.Delivered, 0), await Fate(w));
    }

    [Fact]
    public async Task A_message_waits_until_the_agent_has_drawn_its_box_and_the_card_says_so()
    {
        var (w, _) = await Talking();
        w.Terminal.Drawn = false;
        w.EndTurn();

        await Pass(w, seconds: 119);
        Assert.Equal("Your message is waiting and goes in when the agent takes it.", await WaitsBecause(w));
        await Pass(w, seconds: 1);
        await Pass(w, seconds: 3600);

        Assert.Empty(w.Terminal.Sent);
        Assert.Equal((CardWakeState.Waiting, 0), await Fate(w));
        Assert.Equal(NotReady, await WaitsBecause(w));

        w.Terminal.Drawn = true;
        await Pass(w, seconds: 2);
        Assert.Equal([Line], w.Terminal.Sent);
    }

    [Fact]
    public async Task An_agent_that_was_not_resumed_is_not_asked_for_its_box()
    {
        var (w, _) = await Talking();
        w.Views.Mode = LaunchMode.Open;
        w.Terminal.Drawn = false;
        w.EndTurn();

        await Pass(w);

        Assert.Equal([Line], w.Terminal.Sent);
    }

    [Theory]
    [InlineData(CardReplySend.Unchecked)]
    [InlineData(CardReplySend.Unknown)]
    public async Task An_unproven_message_that_the_conversation_holds_is_delivered_and_the_next_one_goes(CardReplySend unproven)
    {
        var (w, talk) = await Talking();
        await Lose(w, unproven);
        Says(w, talk, Line);

        await Pass(w, seconds: 2);

        Assert.Equal((CardWakeState.Delivered, 0), await Fate(w));
        Assert.Equal([Line], w.Terminal.Sent);
        Assert.Equal(1, await w.Count(EventTypes.BoardCardReplied));
        await w.Keep(Second);
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(Second, Token)).Value!.State);
    }

    [Fact]
    public async Task A_message_that_the_agent_wrapped_as_a_pasted_text_counts_as_arrived()
    {
        var (w, talk) = await Talking(LongLine);
        await Lose(w);
        Says(w, talk, "<pasted_content id=\"5e65\">\n" + LongLine.Replace("done, ", "done,\n", StringComparison.Ordinal) + "\n</pasted_content>");

        await Pass(w, seconds: 2);

        Assert.Equal((CardWakeState.Delivered, 0), await Fate(w));
    }

    [Fact]
    public async Task A_message_that_never_got_there_goes_out_once_more_by_itself()
    {
        var (w, talk) = await Talking();
        await Lose(w);

        await Pass(w, seconds: 29);
        Assert.Equal((CardWakeState.Uncertain, 0), await Fate(w));

        w.Terminal.Next = CardReplySend.Sent;
        await Pass(w, seconds: 60);
        Assert.Equal((CardWakeState.Delivered, 0), await Fate(w));
        Says(w, talk, Line);
        await Pass(w, seconds: 600);

        Assert.Equal([Line, Line], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_message_goes_out_at_most_once_more_and_then_the_card_says_what_happened()
    {
        var (w, talk) = await Talking();
        await Lose(w);

        for (var i = 0; i < 10; i++)
        {
            await Pass(w, seconds: 40);
        }

        Assert.Equal([Line, Line], w.Terminal.Sent);
        Assert.Equal((CardWakeState.Uncertain, 0), await Fate(w));
        Assert.Equal("Sent twice, and Sindri saw it arrive neither time. Release it to drop it, or release it and send it again.", await Pending(w));

        Says(w, talk, Line);
        await Pass(w, seconds: 600);
        Assert.Equal((CardWakeState.Delivered, 0), await Fate(w));
    }

    [Fact]
    public async Task A_second_try_that_the_terminal_refuses_is_not_counted_and_the_message_stays_uncertain()
    {
        var (w, _) = await Talking();
        await Lose(w);

        w.Terminal.Next = CardReplySend.Refused;
        await Pass(w, seconds: 60);
        Assert.Equal((CardWakeState.Uncertain, 0), await Fate(w));

        w.Terminal.Next = CardReplySend.Sent;
        await Pass(w, seconds: 60);
        Assert.Equal((CardWakeState.Delivered, 0), await Fate(w));
    }

    [Theory]
    [InlineData("go on")]
    [InlineData("  go on")]
    [InlineData("3 tests fail")]
    [InlineData("\u00dcber den Test")]
    [InlineData("\u7d9a\u3051\u3066")]
    public async Task Plain_text_goes_out_again(string text) => Assert.Equal([text, text], await SentAfterALoss(text));

    [Fact]
    public async Task Only_plain_text_goes_out_again()
    {
        foreach (var first in Enumerable.Range(' ', '\u007f' - ' ').Select(static c => (char)c).Where(static c => !char.IsLetterOrDigit(c)))
        {
            foreach (var text in new[] { first + "go on", " \t " + first + "go on" }.Where(t => first != ' '))
            {
                Assert.Equal([text], await SentAfterALoss(text));
            }
        }
    }

    [Theory]
    [InlineData(CardReplySend.Unknown, true)]
    [InlineData(CardReplySend.Unchecked, false)]
    public async Task At_most_once_more_and_the_card_says_why(CardReplySend unproven, bool atOnce)
    {
        var (w, talk) = await Talking();
        (w.Terminal.Holding, w.Terminal.EmptyBox) = (atOnce, false);
        await Lose(w, unproven);
        w.Terminal.Holding = true;
        await Pass(w, seconds: 2);
        Assert.Equal("A message may not have arrived. Check the agent's terminal, then release it.", await Pending(w));

        (w.Terminal.Holding, w.Terminal.EmptyBox) = (false, true);
        await Pass(w, seconds: 60);
        await Pass(w, seconds: 600);

        Assert.Equal([Line], w.Terminal.Sent);
        Assert.Equal((CardWakeState.Uncertain, 0), await Fate(w));
        Assert.Equal("Not sent, removed in the terminal. Release it to drop it, or release it and send it again.", await Pending(w));

        Says(w, talk, Line);
        await Pass(w, seconds: 600);
        Assert.Equal((CardWakeState.Delivered, 0), await Fate(w));
    }

    [Theory]
    [InlineData(599, 2)]
    [InlineData(600, 1)]
    public async Task At_most_once_more_and_never_late(int age, int sent)
    {
        var (w, _) = await Talking();
        await Lose(w);

        await Pass(w, seconds: age);
        await Pass(w, seconds: 600);

        Assert.Equal(sent, w.Terminal.Sent.Count);
        Assert.Equal((CardWakeState.Uncertain, 0), await Fate(w));
    }

    [Fact]
    public async Task A_message_whose_agent_ended_without_it_stays_uncertain()
    {
        var (w, _) = await Talking();
        await Lose(w);
        _ = w.Views.Ended.Add(_launch);
        w.Terminal.Now = TerminalInput.Missing;
        w.Terminal.EmptyBox = false;

        await Pass(w, seconds: 60);

        Assert.Equal((CardWakeState.Uncertain, 0), await Fate(w));
        Assert.Equal([Line], w.Terminal.Sent);
    }

    [Theory]
    [InlineData("a turn began")]
    [InlineData("the box holds text")]
    [InlineData("somebody wrote something else")]
    [InlineData("the agent said something")]
    [InlineData("a longer word holds the short text")]
    [InlineData("no conversation can be read")]
    [InlineData("the end is recorded and the terminal still lives")]
    public async Task What_stays_unclear_is_not_sent_again_and_blocks_the_card(string why)
    {
        var (w, talk) = await Talking();
        await Lose(w);
        switch (why)
        {
            case "a turn began":
                w.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
                w.EndTurn();
                break;
            case "the box holds text": w.Terminal.EmptyBox = false; break;
            case "somebody wrote something else": Says(w, talk, "stop"); break;
            case "the agent said something": Says(w, talk, "Done.", yours: false); break;
            case "a longer word holds the short text": Says(w, talk, "let us go only there"); break;
            case "no conversation can be read": talk.Lines.Clear(); break;
            default:
                _ = w.Views.Ended.Add(_launch);
                w.Terminal.EmptyBox = false;
                break;
        }

        await Pass(w, seconds: 60);
        await Pass(w, seconds: 600);

        Assert.Equal((CardWakeState.Uncertain, 0), await Fate(w));
        Assert.Equal([Line], w.Terminal.Sent);
    }

    [Fact]
    public async Task The_time_a_message_was_typed_stays_over_a_second_try_and_goes_with_a_refusal()
    {
        var (w, _) = await Talking();
        w.Terminal.Next = CardReplySend.Refused;
        w.EndTurn();
        await Pass(w);
        Assert.Null((await w.Wakes.Find(First, Token)).Value!.Typed);

        w.Terminal.Next = CardReplySend.Unchecked;
        await Pass(w, seconds: 60);
        var typed = w.Slice.Clock.GetUtcNow();
        await Pass(w, seconds: 60);

        Assert.Equal([Line, Line, Line], w.Terminal.Sent);
        Assert.Equal(typed, (await w.Wakes.Find(First, Token)).Value!.Typed);
    }

    [Fact]
    public async Task The_same_words_from_before_the_message_prove_nothing()
    {
        var (w, talk) = await Talking();
        Says(w, talk, Line);
        w.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
        await Lose(w);

        await Pass(w, seconds: 2);

        Assert.Equal((CardWakeState.Uncertain, 0), await Fate(w));
    }

    [Fact]
    public async Task After_a_restart_a_message_that_arrived_is_delivered_and_an_idle_agents_missing_one_stays_uncertain()
    {
        var (w, talk) = await Talking();
        await Lose(w);
        w = await Restarted(w, talk);

        await Pass(w, seconds: 60);
        Assert.Equal((CardWakeState.Uncertain, 0), await Fate(w));

        Says(w, talk, Line);
        await Pass(w, seconds: 60);
        Assert.Equal((CardWakeState.Delivered, 0), await Fate(w));
        Assert.Equal([Line], w.Terminal.Sent);
    }

    [Fact]
    public async Task After_a_restart_an_equal_earlier_message_does_not_prove_a_lost_one()
    {
        var (w, talk) = await TwoEqual();
        Says(w, talk, Line);   // the first one, later than the second was kept
        w.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
        await LoseSecond(w);

        w = await Restarted(w, talk);
        await Pass(w, seconds: 60);
        await Pass(w, seconds: 600);

        Assert.Equal((CardWakeState.Delivered, 0), await Fate(w));
        Assert.Equal((CardWakeState.Uncertain, 0), await Fate(w, Second));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task One_line_of_the_conversation_proves_only_one_message(bool restart)
    {
        var (w, talk) = await TwoEqual();
        await LoseSecond(w);
        w = restart ? await Restarted(w, talk) : w;

        Says(w, talk, Line);   // the first one, written late
        await Pass(w, seconds: 60);
        Assert.Equal((CardWakeState.Uncertain, 0), await Fate(w, Second));

        Says(w, talk, Line);
        await Pass(w, seconds: 600);
        Assert.Equal((CardWakeState.Delivered, 0), await Fate(w, Second));
    }

    [Fact]
    public async Task A_message_a_person_released_is_not_taken_up_again()
    {
        var (w, _) = await Talking();
        await Lose(w);
        Assert.True((await w.Wakes.Release(_card, First, Token)).Value);

        Assert.False((await w.Wakes.Again(First, Token)).Value);
        _ = await w.Wakes.Arrived(First, Token);

        Assert.Equal((CardWakeState.Released, 0), await Fate(w));
    }

    // a card whose agent was resumed, with one kept message and a conversation that holds none of it
    private async Task<(World World, FakeMateTranscript Talk)> Talking(string line = Line, string? home = null)
    {
        var w = await World.Start(home ?? _home.Path);
        w.Views.Session = SessionId.From(Talk);
        w.Views.Mode = LaunchMode.Resume;
        var talk = new FakeMateTranscript();
        talk.Lines[Talk] = [];
        _ = w.Files.Reporting.Add(_launch);
        _ = await w.Wakes.Add(new NewCardWake(_card, First, "hash", line, "owner") { Actor = "human:cli" }, Token);
        return (Listening(w, talk), talk);
    }

    // a delivery that remembers nothing yet
    private static World Listening(World w, FakeMateTranscript talk)
    {
        var turns = new CardWakeTurns(w.Slice.Clock);
        var history = new Host.Boards.BoardWakeHistoryAdapter(new Infrastructure.Ledger.CardWakeHistory(w.Ledger, w.Slice.Events, new PassThroughScrubber(), w.Slice.Held));
        var ports = new CardWakePorts(w.Wakes, history, w.Cards, w.Files, new CardTerminal(w.Terminal, w.Targets), w.Briefing);
        return w with { Delivery = new CardWakeDelivery(ports, w.Targets, turns, w.Slice.Clock, arrival: new CardWakeArrival(ports, w.Targets, turns, talk)), Turns = turns };
    }

    private static async Task<World> Restarted(World w, FakeMateTranscript talk)
    {
        var fresh = Listening(w, talk);
        Assert.True((await fresh.Delivery.Start(Token)).IsSuccess);
        return fresh;
    }

    // two messages with the same words were kept at one time, and the first was typed and proven a second later
    private async Task<(World World, FakeMateTranscript Talk)> TwoEqual()
    {
        var (w, talk) = await Talking();
        await w.Keep(Second);
        w.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
        w.EndTurn();
        await Pass(w);
        Assert.Equal((CardWakeState.Delivered, 0), await Fate(w));
        w.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
        return (w, talk);
    }

    private static async Task LoseSecond(World w)
    {
        w.Terminal.Next = CardReplySend.Unchecked;
        w.EndTurn();
        await Pass(w);
        Assert.Equal((CardWakeState.Uncertain, 0), await Fate(w, Second));
        Assert.Equal([Line, Line], w.Terminal.Sent);
    }

    private async Task<IReadOnlyList<string>> SentAfterALoss(string text)
    {
        using var home = new TempHome();
        var (w, _) = await Talking(text, home.Path);
        await Lose(w);
        await Pass(w, seconds: 60);
        return w.Terminal.Sent;
    }

    // what the opened card says of the message that blocks it
    private static async Task<string?> Pending(World w) => (await Shown(w)).Reason;

    // what the opened card says of the message that waits
    private static async Task<string> WaitsBecause(World w) => Assert.Single((await Shown(w)).Waiting!).Note;

    private static async Task<CardReplyState> Shown(World w)
    {
        var resume = new CardAgentResume(w.Views, w.Ledger, w.Slice.Events, w.Slice.Held, new OpenRequests(w.Slice.Clock), new OneCard(), w.Old);
        var seats = new CardSeats(w.Targets, w.Wakes, w.Views, w.Files, resume, new CardSeatNotes(resume, new PassThroughScrubber(), turns: w.Turns));
        var seat = await seats.Read((await new OneCard().Get(_card, Token)).Value!, Token);
        Assert.True(seat.IsSuccess, seat.IsError ? seat.Error.Message : null);
        return CardWakeSentences.WithReasons(CardWakeSentences.Add(new CardReplyState("ready"), (await w.Wakes.Open(_card, Token)).Value), seat.Value);
    }

    private static async Task Lose(World w, CardReplySend unproven = CardReplySend.Unchecked)
    {
        w.Terminal.Next = unproven;
        w.EndTurn();
        await Pass(w);
        Assert.Equal((CardWakeState.Uncertain, 0), await Fate(w));
    }

    private static void Says(World w, FakeMateTranscript talk, string text, bool yours = true) =>
        talk.Lines[Talk] = [.. talk.Lines[Talk], new MateLine(talk.Lines[Talk].Count + 1, yours, w.Slice.Clock.GetUtcNow(), text)];

    private static async Task Pass(World w, int seconds = 0)
    {
        w.Slice.Clock.Advance(TimeSpan.FromSeconds(seconds));
        var done = await w.Delivery.Pass(Token);
        Assert.True(done.IsSuccess, done.IsError ? done.Error.Message : null);
    }

    private static async Task<(CardWakeState State, int Tries)> Fate(World w, string request = First)
    {
        var wake = (await w.Wakes.Find(request, Token)).Value!;
        return (wake.State, wake.Tries);
    }

    private sealed partial record World
    {
        /// <summary>What the delivery remembers of the messages it typed.</summary>
        public CardWakeTurns? Turns { get; init; }
    }
}
