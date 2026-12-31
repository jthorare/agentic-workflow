using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Sessions;
using Aw.Sindri.Features.WakeCardAgent;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A start or a resume that is under way (issue 6774): what is taken back, what the agent gets, and what the seat reads.</summary>
public sealed partial class CardReplyServiceTests
{
    private const string Fourth = "44444444-4444-4444-8444-444444444444";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_text_that_a_start_carries_is_not_taken_back(bool carriedFromAFailedStart)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: Typed), Token);
        if (carriedFromAFailedStart)
        {
            first.Views.Launches.Add(Failed(Assert.Single(await Requests(w))));
            _ = await waker.Handle(Wake(Second, text: string.Empty), Token);
        }

        var refused = await first.Canceller().Handle(new CancelCardWakeRequest(First), Token);

        Assert.Equal(SindriErrors.WakeAlreadySent.Code, refused.IsError ? refused.Error.Code : "cancelled");
    }

    [Fact]
    public async Task A_text_of_a_failed_start_is_taken_back()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: Typed), Token);
        first.Views.Launches.Add(Failed(Assert.Single(await Requests(w))));

        var back = await first.Canceller().Handle(new CancelCardWakeRequest(First), Token);

        Assert.Equal(Typed, back.Value.Text);
    }

    [Theory]
    [InlineData("overrun")]
    [InlineData("stale")]
    [InlineData("environment")]
    public async Task A_lost_agent_is_not_proven_gone_by_a_scan_that_could_not_see(string problem)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Lost) with { Id = asked.Launch, Item = asked.Item });
        first.Broken(problem switch
        {
            "overrun" => SessionProblems.Overrun,
            "stale" => SessionProblems.Stale(SessionProblems.StaleAfter, age: null),
            _ => SessionProblems.Source(problem),
        });

        var refused = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.Equal(SindriErrors.WakeAgentUnreachable.Code, refused.IsError ? refused.Error.Code : refused.Value.Outcome);
    }

    [Fact]
    public async Task The_texts_of_a_start_keep_their_order()
    {
        var w = await World.Start(_home.Path);
        var first = await Never.Start(w);
        var waker = first.Waker();
        using (w.Slice.Callers.Enter(Caller("session")))
        {
            _ = await waker.Handle(Wake(First, "mate"), Token);
        }

        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await waker.Handle(Wake(Second, text: Typed), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Failed(asked));
        _ = await waker.Handle(Wake(Third, text: string.Empty), Token);

        var say = (await Requests(w))[1].Say!;
        var agent = say.IndexOf("[From session:", StringComparison.Ordinal);
        var owner = say.IndexOf("The owner adds: " + Typed, StringComparison.Ordinal);
        Assert.True(agent >= 0 && owner > agent, say);
    }

    [Fact]
    public async Task A_repeated_id_keeps_its_place_among_the_texts()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: "Words one."), Token);
        first.Views.Launches.Add(Failed(Assert.Single(await Requests(w))));
        _ = await waker.Handle(Wake(Second, text: "Words two."), Token);
        first.Views.Launches.Add(Failed((await Requests(w))[1]));

        _ = await waker.Handle(Wake(First, text: "Words one."), Token);

        Assert.EndsWith("The owner adds: Words one. Words two.", (await Requests(w))[2].Say, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_text_for_a_resume_goes_into_the_new_agent_when_the_conversation_is_lost()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        _ = await waker.Handle(Wake(Second, text: string.Empty), Token);
        var resumed = (await Requests(w))[1];
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = resumed.Launch, Item = resumed.Item, Mode = LaunchMode.Resume, Sequence = 2 });
        _ = await waker.Handle(Wake(Third, text: Typed), Token);
        var third = (await Requests(w))[2];
        first.Views.Launches.Add(Lost(third, sequence: 3));

        _ = await waker.Handle(Wake(Fourth, text: string.Empty), Token);

        Assert.EndsWith(Typed, (await Requests(w))[3].Say, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData(Typed)]
    public async Task A_resume_reads_starting_until_its_launch_has_started_or_failed(string text)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var (waker, asked) = await EndedOnce(w, first);
        _ = await waker.Handle(Wake(Second, text: text), Token);
        var resumed = (await Requests(w))[1];
        var session = "claude-code/" + LaunchSessionName.For(resumed.Launch);

        var unfolded = (await first.Seat()).Value;
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = resumed.Launch, Item = resumed.Item, Mode = LaunchMode.Resume, State = LaunchState.Requested, SessionId = null, Ended = null, Sequence = 2 });
        var requested = (await first.Seat()).Value;
        _ = await waker.Handle(Wake(Third, text: string.Empty), Token);

        Assert.All([unfolded, requested], seat => Assert.Equal(("starting", "wake", "mate", resumed.Launch.Value, session), (seat.State, seat.Route, seat.Occupant, seat.Launch, seat.Session)));
        Assert.All(requested.Waiting, static message => Assert.Null(message.Note));
        Assert.Equal(2, (await Requests(w)).Count);
        Assert.NotEqual(asked.Launch, resumed.Launch);
    }

    [Theory]
    [InlineData("SND-LAUNCH-016", true)]
    [InlineData("SND-LAUNCH-006", false)]
    public async Task A_failed_resume_reads_ended_again(string code, bool resumable)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var (waker, asked) = await EndedOnce(w, first);
        _ = await waker.Handle(Wake(Second, text: string.Empty), Token);
        var resumed = (await Requests(w))[1];
        first.Views.Launches.Add(Lost(resumed, sequence: 2) with { Code = code });

        var seat = (await first.Seat()).Value;

        Assert.Equal(("ended", "wake", "none", resumable, asked.Launch.Value), (seat.State, seat.Route, seat.Occupant, seat.Resumable, seat.Launch));
    }

    [Fact]
    public async Task A_resumed_agent_that_ended_reads_ended_with_its_own_session()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var (waker, _) = await EndedOnce(w, first);
        _ = await waker.Handle(Wake(Second, text: string.Empty), Token);
        var resumed = (await Requests(w))[1];
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = resumed.Launch, Item = resumed.Item, Mode = LaunchMode.Resume, Sequence = 2 });

        var seat = (await first.Seat()).Value;

        Assert.Equal(("ended", true, resumed.Launch.Value), (seat.State, seat.Resumable, seat.Launch));
    }

    [Fact]
    public async Task A_resume_that_stopped_after_the_card_link_is_asked_for_again()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var (waker, asked) = await EndedOnce(w, first);
        var next = LaunchId.From("LCH-" + CardFirstLook.Hex($"wake|{asked.Launch.Value}|0"));
        await LinkOnly(first, next);

        var seat = (await first.Seat()).Value;
        var told = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.Equal(("ended", "wake", true, asked.Launch.Value), (seat.State, seat.Route, seat.Resumable, seat.Launch));
        Assert.Equal(("resumed", next.Value), told.IsError ? (told.Error.Code, told.Error.Message) : (told.Value.Outcome, told.Value.Launch));
        Assert.Equal(2, (await Requests(w)).Count);
    }

    [Fact]
    public async Task A_replacement_that_stopped_after_the_card_link_is_asked_for_again()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var (waker, _) = await EndedOnce(w, first);
        _ = await waker.Handle(Wake(Second, text: string.Empty), Token);
        first.Views.Launches.Add(Lost((await Requests(w))[1], sequence: 2));
        var next = LaunchId.From("LCH-" + CardFirstLook.Hex($"wake-first|{_card.Value}|1"));
        await LinkOnly(first, next);

        var seat = (await first.Seat()).Value;
        var told = await waker.Handle(Wake(Third, text: string.Empty), Token);

        Assert.Equal(("ended", "wake", false), (seat.State, seat.Route, seat.Resumable));
        Assert.Equal(("started", next.Value), told.IsError ? (told.Error.Code, told.Error.Message) : (told.Value.Outcome, told.Value.Launch));
        Assert.Equal(3, (await Requests(w)).Count);
    }

    [Fact]
    public async Task A_first_start_that_stopped_after_the_card_link_is_asked_for_again()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        var next = LaunchId.From("LCH-" + CardFirstLook.Hex($"wake-first|{_card.Value}|0"));
        await LinkOnly(first, next);

        var seat = (await first.Seat()).Value;
        var told = await waker.Handle(Wake(First, text: string.Empty), Token);

        Assert.Equal(("none", "wake"), (seat.State, seat.Route));
        Assert.Equal(("started", next.Value), told.IsError ? (told.Error.Code, told.Error.Message) : (told.Value.Outcome, told.Value.Launch));
        _ = Assert.Single(await Requests(w));
    }

    [Theory]
    [InlineData(true, "")]
    [InlineData(true, Typed)]
    [InlineData(false, "")]
    [InlineData(false, Typed)]
    public async Task The_same_id_after_a_stop_starts_what_was_not_asked_for(bool resume, string text)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = resume ? (await EndedOnce(w, first)).Waker : first.Waker();
        var before = (await Requests(w)).Count;
        first.Cards.Stops = true;
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await waker.Handle(Wake(Second, text: text), Token));
        first.Cards.Stops = false;

        var again = await waker.Handle(Wake(Second, text: text), Token);

        var asked = (await Requests(w))[before];
        Assert.Equal((resume ? "resumed" : "started", asked.Launch.Value), again.IsError ? (again.Error.Code, again.Error.Message) : (again.Value.Outcome, again.Value.Launch));
        Assert.Equal(before + 1, (await Requests(w)).Count);
    }

    [Fact]
    public async Task A_message_with_no_text_is_never_typed_and_holds_nothing_back()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var (waker, _) = await EndedOnce(w, first);
        first.Cards.Stops = true;
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await waker.Handle(Wake(Second, text: string.Empty), Token));
        first.Cards.Stops = false;
        _ = await waker.Handle(Wake(Third, text: string.Empty), Token);
        var resumed = (await Requests(w))[1];
        first.Views.Launches.Add(Running(resumed) with { Mode = LaunchMode.Resume, Sequence = 2 });
        w.Files.EndTurn(resumed.Launch, w.Slice.Clock.GetUtcNow());

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        var typed = w.Terminal.Sent.Count;
        var state = (await w.Wakes.Find(Second, Token)).Value!.State;
        var told = await waker.Handle(Wake(Fourth, text: Typed), Token);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal((0, CardWakeState.Delivered), (typed, state));
        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(Typed, Assert.Single(w.Terminal.Sent));
        Assert.Null((await w.Ledger.ByKey($"{EventTypes.BoardCardReplied}:{_card.Value}:{Second}", Token)).Value);
    }

    // what a stop between the two writes leaves behind
    private static async Task LinkOnly(Never first, LaunchId launch) =>
        Assert.True((await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(launch)), Token)).IsSuccess);

    private static async Task<(WakeCardAgentService Waker, ItemOpenRequested Asked)> EndedOnce(World w, Never first)
    {
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        return (waker, asked);
    }

    // a resume that found no conversation
    private static LaunchRow Lost(ItemOpenRequested asked, long sequence) =>
        Failed(asked) with { Mode = LaunchMode.Resume, Code = SindriErrors.LaunchNoSession.Code, Sequence = sequence };
}
