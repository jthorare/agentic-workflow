using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A wake of a card whose agent ended without a conversation: Claude Code was closed before it wrote one, so there is nothing to resume.</summary>
public sealed partial class CardReplyServiceTests
{
    private static SandboxSummary Sandboxed { get; } = new(SandboxMechanism.Bubblewrap, "9f2c0a41d8e6", ["/work"], ["model"], NetworkMode.Enforce, InnerState.On,
        new SandboxLimitsSummary("12GiB", "400%", 2048), new SandboxCredentialsSummary(GithubCredentials.None), ModelLoginSource.OwnerCopy);

    [Fact]
    public async Task An_agent_that_ended_before_its_first_turn_is_replaced_not_resumed()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        _ = first.Transcripts.Without(EndedConversation);

        var seat = (await first.Seat()).Value;
        var told = await waker.Handle(Wake(Second, text: Typed), Token);

        Assert.Equal(("ended", "wake", false), (seat.State, seat.Route, seat.Resumable));
        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        var next = (await Requests(w))[1];
        Assert.Equal(("started", "new", next.Launch.Value), (told.Value.Outcome, told.Value.Conversation, told.Value.Launch));
        Assert.Equal((LaunchMode.Open, asked.Item), (next.Mode, next.Item));
        Assert.EndsWith(Typed, next.Say, StringComparison.Ordinal);
        _ = Assert.Single(await Items(w));
    }

    [Fact]
    public async Task After_a_resume_that_found_no_conversation_the_next_press_starts_a_new_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        _ = await waker.Handle(Wake(Second, text: Typed), Token);
        var resumed = (await Requests(w))[1];
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = resumed.Launch, Item = resumed.Item, Mode = LaunchMode.Resume, Sequence = 2 });
        _ = first.Transcripts.Without(EndedConversation);

        var told = await waker.Handle(Wake(Third, text: string.Empty), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        var next = (await Requests(w))[2];
        Assert.Equal(("started", "new", next.Launch.Value), (told.Value.Outcome, told.Value.Conversation, told.Value.Launch));
        Assert.Equal((LaunchMode.Open, asked.Item), (next.Mode, next.Item));
        Assert.EndsWith(Typed, next.Say, StringComparison.Ordinal);   // the text the resume was kept for never arrived
    }

    [Fact]
    public async Task A_sandboxed_launch_is_resumed_because_where_it_wrote_is_not_read()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Sandbox = Sandboxed });
        _ = first.Transcripts.Without(EndedConversation);

        var told = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.Equal(("resumed", "same"), (told.Value.Outcome, told.Value.Conversation));
    }

    [Fact]
    public async Task The_typed_text_is_not_delivered_until_the_agent_wrote_it_down_and_goes_into_the_next_start()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: Typed), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Running(asked));
        _ = first.Transcripts.Without(EndedConversation);

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);   // the agent sits at Claude Code's trust question
        var atTheQuestion = ((await w.Wakes.Find(First, Token)).Value!.State, await Replied(w, First));
        first.Views.Launches[0] = Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item };
        var told = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.Equal((CardWakeState.Waiting, false), atTheQuestion);
        Assert.Equal("started", told.Value.Outcome);
        Assert.EndsWith(Typed, (await Requests(w))[1].Say, StringComparison.Ordinal);
        Assert.Empty(w.Terminal.Sent);
    }

    [Fact]
    public async Task The_typed_text_is_delivered_once_the_conversation_exists()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: Typed), Token);
        first.Views.Launches.Add(Running(Assert.Single(await Requests(w))));
        _ = first.Transcripts.Without(EndedConversation);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        _ = first.Transcripts.With(EndedConversation, KnownInstants.Epoch);   // the question is answered and the first message is in
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal((CardWakeState.Delivered, true), ((await w.Wakes.Find(First, Token)).Value!.State, await Replied(w, First)));
        Assert.Empty(w.Terminal.Sent);
    }

    [Fact]
    public async Task A_queued_text_of_a_card_with_no_conversation_goes_into_the_new_agent_once_and_is_no_error_while_it_waits()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        _ = await waker.Handle(Wake(Second, text: Typed), Token);
        var resumed = (await Requests(w))[1];
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = resumed.Launch, Item = resumed.Item, Mode = LaunchMode.Resume, Sequence = 2 });
        _ = first.Transcripts.Without(EndedConversation);

        var stuck = await first.Delivery.Pass(Token);
        _ = await waker.Handle(Wake(Third, text: string.Empty), Token);
        var next = (await Requests(w))[2];
        first.Views.Launches.Add(Running(next) with { SessionId = SessionId.From(OtherConversation), Sequence = 3 });
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.True(stuck.IsSuccess, stuck.IsError ? stuck.Error.Message : null);
        Assert.Equal(next.Say!.IndexOf(Typed, StringComparison.Ordinal), next.Say.LastIndexOf(Typed, StringComparison.Ordinal));
        Assert.EndsWith(Typed, next.Say, StringComparison.Ordinal);
        Assert.Equal((CardWakeState.Delivered, true), ((await w.Wakes.Find(Second, Token)).Value!.State, await Replied(w, Second)));
        Assert.Empty((await w.Wakes.Open(_card, Token)).Value);
        Assert.Empty(w.Terminal.Sent);
    }

    // why: the new agent gets the text once the question is answered, so it must not read as written for another agent
    [Fact]
    public async Task A_text_the_new_agent_will_get_reads_as_waiting_for_it_not_as_stranded()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        _ = await waker.Handle(Wake(Second, text: Typed), Token);
        var resumed = (await Requests(w))[1];
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = resumed.Launch, Item = resumed.Item, Mode = LaunchMode.Resume, Sequence = 2 });
        _ = first.Transcripts.Without(EndedConversation);
        _ = await waker.Handle(Wake(Third, text: string.Empty), Token);
        first.Views.Launches.Add(Running((await Requests(w))[2]) with { SessionId = SessionId.From(OtherConversation), Sequence = 3 });
        _ = first.Transcripts.Without(OtherConversation);

        var replies = await first.Replies();

        Assert.Equal((Second, "Your message is waiting and goes in when the agent takes it."), replies.Waiting!.Select(static one => (one.ReplyId.Value, one.Note)).Single());
    }

    [Fact]
    public async Task An_agent_that_still_sits_at_the_trust_question_is_not_replaced()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        first.Views.Launches.Add(Running(Assert.Single(await Requests(w))));
        _ = first.Transcripts.Without(EndedConversation);

        var seat = (await first.Seat()).Value;
        _ = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.False(string.Equals(seat.State, "ended", StringComparison.Ordinal), seat.State);
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task Two_presses_and_a_repeat_after_a_silent_end_start_one_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        _ = first.Transcripts.Without(EndedConversation);

        var both = await Task.WhenAll(
            Task.Run(async () => await waker.Handle(Wake(Second, text: string.Empty), Token), Token),
            Task.Run(async () => await waker.Handle(Wake(Third, text: string.Empty), Token), Token));
        var again = await waker.Handle(Wake(Second, text: string.Empty), Token);

        var next = (await Requests(w))[1];
        Assert.Equal(2, (await Requests(w)).Count);
        Assert.All([both[0], both[1], again], one => Assert.Equal(next.Launch.Value, one.Value.Launch));
        _ = Assert.Single(await Items(w));
    }

    [Fact]
    public async Task A_session_id_Sindri_did_not_choose_is_resumed_as_before()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, SessionId = null, ReportedSessionId = SessionId.From(EndedConversation) });
        _ = first.Transcripts.Without(EndedConversation);

        var told = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.Equal(("resumed", "same"), (told.Value.Outcome, told.Value.Conversation));
    }

    // why: T3 runs Claude itself, so the session id Sindri chose never reaches it and no transcript carries it
    [Fact]
    public async Task A_launch_the_T3_host_ran_is_resumed_and_gets_its_text_once()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: Typed), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Running(asked) with { Attach = T3Attach });
        _ = first.Transcripts.Without(EndedConversation);

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        var delivered = (await w.Wakes.Find(First, Token)).Value!.State;
        first.Views.Launches[0] = Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Attach = T3Attach };
        var told = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.Equal(CardWakeState.Delivered, delivered);
        Assert.Equal(("resumed", "same"), (told.Value.Outcome, told.Value.Conversation));
    }

    // why: a Claude with another config folder writes where Sindri does not look; a finished turn still proves the conversation
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_launch_with_a_finished_turn_is_resumed_whatever_the_file_look_says(bool failed)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        if (failed)
        {
            w.Files.FailTurn(asked.Launch, KnownInstants.Epoch);
        }
        else
        {
            w.Files.EndTurn(asked.Launch, KnownInstants.Epoch);
        }

        _ = first.Transcripts.Without(EndedConversation);

        var told = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.Equal(("resumed", "same"), (told.Value.Outcome, told.Value.Conversation));
    }

    [Fact]
    public async Task A_silent_resume_of_a_conversation_that_had_a_turn_is_resumed_again()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        w.Files.EndTurn(asked.Launch, KnownInstants.Epoch);
        _ = first.Transcripts.Without(EndedConversation);
        _ = await waker.Handle(Wake(Second, text: string.Empty), Token);
        var resumed = (await Requests(w))[1];
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = resumed.Launch, Item = resumed.Item, Mode = LaunchMode.Resume, Sequence = 2 });

        var told = await waker.Handle(Wake(Third, text: string.Empty), Token);

        Assert.Equal(("resumed", "same"), (told.Value.Outcome, told.Value.Conversation));
    }

    private static string[] T3Attach { get; } = ["open", "t3code://threads/env/thread"];

    private const string OtherConversation = "0c0c0c0c-0c0c-4c0c-8c0c-0c0c0c0c0c0c";

    private static async Task<bool> Replied(World w, string request) =>
        (await w.Ledger.ByKey($"{EventTypes.BoardCardReplied}:{_card.Value}:{request}", Token)).Value is not null;
}
