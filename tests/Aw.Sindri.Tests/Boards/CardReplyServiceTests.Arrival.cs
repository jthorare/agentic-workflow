using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Mate;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What becomes of a message that Sindri typed and could not prove (issue 7124): the agent's own conversation says whether it arrived.</summary>
public sealed partial class CardReplyServiceTests
{
    private const string Talk = "33333333-3333-4333-8333-333333333333";
    private const string LongLine = "The review of your pull request is done, read its two open threads";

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
    public async Task A_resumed_agent_that_never_draws_a_box_gets_its_message_after_two_minutes()
    {
        var (w, _) = await Talking();
        w.Terminal.Drawn = false;
        w.EndTurn();

        await Pass(w, seconds: 119);
        Assert.Empty(w.Terminal.Sent);
        await Pass(w, seconds: 1);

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
        Assert.Equal((CardWakeState.Delivered, 1), await Fate(w));
        Says(w, talk, Line);
        await Pass(w, seconds: 600);

        Assert.Equal([Line, Line], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_message_whose_agent_ended_without_it_waits_for_the_next_agent()
    {
        var (w, _) = await Talking();
        await Lose(w);
        _ = w.Views.Ended.Add(_launch);
        w.Terminal.Now = TerminalInput.Missing;

        await Pass(w, seconds: 60);

        Assert.Equal((CardWakeState.Waiting, 1), await Fate(w));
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
    public async Task A_slash_command_that_left_no_line_is_not_sent_again()
    {
        var (w, _) = await Talking("/model opus");
        await Lose(w);

        await Pass(w, seconds: 60);

        Assert.Equal((CardWakeState.Uncertain, 0), await Fate(w));
        Assert.Equal(["/model opus"], w.Terminal.Sent);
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
        _ = await w.Wakes.Take(_card, ownerOnly: false, Token);
        _ = await w.Wakes.Aim(First, _launch.Value, Token);
        w.EndTurn();
        Assert.True((await w.Delivery.Start(Token)).IsSuccess);

        await Pass(w, seconds: 60);
        Assert.Equal((CardWakeState.Uncertain, 0), await Fate(w));

        Says(w, talk, Line);
        await Pass(w, seconds: 60);
        Assert.Equal((CardWakeState.Delivered, 0), await Fate(w));
        Assert.Empty(w.Terminal.Sent);
    }

    [Fact]
    public async Task A_message_a_person_released_is_not_taken_up_again()
    {
        var (w, _) = await Talking();
        await Lose(w);
        Assert.True((await w.Wakes.Release(_card, First, Token)).Value);

        _ = await w.Wakes.Resolve(First, arrived: false, Token);

        Assert.Equal((CardWakeState.Released, 0), await Fate(w));
    }

    // a card whose agent was resumed, with one kept message and a conversation that holds none of it
    private async Task<(World World, FakeMateTranscript Talk)> Talking(string line = Line)
    {
        var w = await World.Start(_home.Path);
        w.Views.Session = SessionId.From(Talk);
        w.Views.Mode = LaunchMode.Resume;
        var talk = new FakeMateTranscript();
        talk.Lines[Talk] = [];
        var turns = new CardWakeTurns(w.Slice.Clock);
        var history = new CardWakeHistory(w.Ledger, w.Slice.Events, new PassThroughScrubber(), w.Slice.Held);
        var ports = new CardWakePorts(w.Wakes, history, w.Cards, w.Files, new CardTerminal(w.Terminal, w.Targets));
        _ = w.Files.Reporting.Add(_launch);
        _ = await w.Wakes.Add(new NewCardWake(_card, First, "hash", line, "owner") { Actor = "human:cli" }, Token);
        return (w with { Delivery = new CardWakeDelivery(ports, w.Targets, turns, w.Slice.Clock, arrival: new CardWakeArrival(ports, w.Targets, turns, talk)) }, talk);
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

    private static async Task<(CardWakeState State, int Tries)> Fate(World w)
    {
        var wake = (await w.Wakes.Find(First, Token)).Value!;
        return (wake.State, wake.Tries);
    }
}
