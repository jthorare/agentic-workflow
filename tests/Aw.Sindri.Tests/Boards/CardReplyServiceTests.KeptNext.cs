using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.WakeCardAgent;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A kept message goes to the card's newest agent of its own, and a refused start never leaves it waiting for ever (issue 6752).</summary>
public sealed partial class CardReplyServiceTests
{
    private const string Extra = "44444444-4444-4444-8444-444444444444";

    private const string Refusal = "the repo's folder is gone";

    [Fact]
    public async Task A_refused_resume_gives_the_card_a_new_agent_with_the_waiting_texts_in_order()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, resume) = await RefusedResume(w);

        w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        var requests = await Requests(w);
        Assert.Equal(3, requests.Count);
        Assert.Equal((LaunchMode.Open, null), (requests[2].Mode, requests[2].Resumes));
        Assert.NotEqual(resume, requests[2].Launch);
        var say = requests[2].Say!;
        Assert.InRange(say.IndexOf("second words", StringComparison.Ordinal), 0, say.IndexOf("third words", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_older_steps_agent_is_not_brought_back_in_place_of_a_newer_agent_that_can_not_be_resumed()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var step = Step(_runLaunch, sequence: 1);
        var own = Ended(SessionEndReason.Exit) with { Target = AgentId.From("codex"), SessionId = null, Sequence = 2 };

        _ = await Waker(w, new Launches(step, own) { Runs = [Run(StepRun, "succeeded")] }).Handle(Wake(First), Token);

        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task A_press_brings_back_the_newer_codex_agent_that_has_an_id_never_the_older_steps()
    {
        var (w, waker, own) = await NewerCodex();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var told = await waker.Handle(Wake(First, text: string.Empty), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal((own, "codex"), (asked.Resumes, asked.Target.Value));
    }

    // why: a red check, a timer and an agent's wake come with another source than the person's, and none of them is a press
    [Theory]
    [InlineData("owner")]
    [InlineData("mate")]
    public async Task A_message_to_an_ended_codex_agent_is_kept_and_starts_nothing(string source)
    {
        var (w, waker, _) = await NewerCodex();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var told = await waker.Handle(Wake(First, source), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Contains("when you press Resume", told.Value.Note, StringComparison.Ordinal);
        Assert.Empty(await Requests(w));
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(First, Token)).Value!.State);
    }

    // a step's agent, then the card's own Codex agent, which ended with a saved id
    private async Task<(World World, WakeCardAgentService Waker, LaunchId Own)> NewerCodex()
    {
        var w = await World.Start(_home.Path);
        var step = Step(_runLaunch, sequence: 1);
        var own = Ended(SessionEndReason.Exit) with { Target = AgentId.From("codex"), Sequence = 2 };
        return (w, Waker(w, new Launches(step, own) { Runs = [Run(StepRun, "succeeded")] }), own.Id);
    }

    [Fact]
    public async Task A_message_for_an_agent_that_is_over_goes_to_the_agent_the_card_has_now()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var next = Ended(SessionEndReason.Exit) with { Id = _runLaunch, Ended = null, SessionId = SessionId.From("11111111-1111-4111-8111-111111111111"), Sequence = 2 };
        var views = new Launches(Ended(SessionEndReason.Exit), next);
        _ = await w.Wakes.Add(new NewCardWake(_card, First, "h", Line, "owner") { Launch = _launch.Value }, Token);
        var delivery = Delivery(w, views);

        Assert.True((await delivery.Pass(Token)).IsSuccess);
        Assert.True((await delivery.Pass(Token)).IsSuccess);

        Assert.Equal([Line], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_run_that_starts_while_a_pass_brings_an_agent_back_waits_for_the_pass()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var views = new Launches(Ended(SessionEndReason.Exit));
        _ = await w.Wakes.Add(new NewCardWake(_card, First, "h", Line, "owner") { Launch = _launch.Value }, Token);
        var gate = new FakeCardAutomationGate();
        var delivery = Delivery(w, views, gate: gate);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var let = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        views.Reading = () =>
        {
            reached.SetResult();
            return let.Task;
        };

        var pass = delivery.Pass(Token).AsTask();
        await reached.Task;
        var askedWhenTheRunOpened = -1;
        var run = gate.Automated(_card, async (_, _) =>
        {
            askedWhenTheRunOpened = (await Requests(w)).Count;
            views.Runs = [Run(StepRun, "running")];
            return Results.Success(value: true);
        }, Token).AsTask();
        let.SetResult();
        _ = await pass;
        _ = await run;

        Assert.Equal(1, askedWhenTheRunOpened);
    }

    [Fact]
    public async Task A_delivery_that_comes_in_with_the_cards_lock_held_does_not_take_it_again()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var views = new Launches(Ended(SessionEndReason.Exit));
        _ = await w.Wakes.Add(new NewCardWake(_card, First, "h", Line, "owner") { Launch = _launch.Value }, Token);
        var gate = new FakeCardAutomationGate();
        var delivery = Delivery(w, views, gate: gate);

        using var stuck = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var delivered = await gate.Automated(_card, async (_, ct) => await delivery.Card(_card, ct), stuck.Token);

        Assert.True(delivered.IsSuccess, delivered.IsError ? delivered.Error.Message : null);
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task A_message_whose_agent_ends_each_time_gets_three_starts_and_is_then_taken_back_once()
    {
        var (w, views, delivery) = await Kept("owner");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        for (var pass = 0; pass < 8; pass++)
        {
            Assert.True((await delivery.Pass(Token)).IsSuccess);
            await EndEach(w, views);
        }

        Assert.Equal(3, (await Requests(w)).Count);
        var given = (await w.Wakes.Find(First, Token)).Value;
        Assert.Equal((CardWakeState.Cancelled, "The agent ended three times before it took the message."), (given?.State, given?.Dropped));
        _ = Assert.Single(await Said(w), static t => t.StartsWith("Not sent: " + Line, StringComparison.Ordinal) && t.Contains("three times", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_message_is_aimed_at_the_session_asked_for_it()
    {
        var (w, _, delivery) = await Kept("owner");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        _ = await delivery.Pass(Token);

        Assert.Equal(Assert.Single(await Requests(w)).Launch.Value, (await w.Wakes.Find(First, Token)).Value!.Launch);
    }

    [Fact]
    public async Task A_new_message_of_a_person_counts_its_own_starts()
    {
        var (w, views, delivery) = await Kept("owner");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        for (var pass = 0; pass < 5; pass++)
        {
            _ = await delivery.Pass(Token);
            await EndEach(w, views);
        }

        var last = (await Requests(w))[^1].Launch;
        _ = await w.Wakes.Add(new NewCardWake(_card, Second, "h2", Line, "owner") { Launch = last.Value }, Token);
        _ = await delivery.Pass(Token);

        Assert.Equal(4, (await Requests(w)).Count);
    }

    [Fact]
    public async Task A_resume_without_a_session_after_ten_minutes_counts_and_the_next_one_is_asked()
    {
        var (w, views, delivery) = await Kept("owner");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await delivery.Pass(Token);
        var asked = Assert.Single(await Requests(w));
        views.Rows.Add(Ended(SessionEndReason.Exit) with
        {
            Id = asked.Launch,
            Mode = LaunchMode.Resume,
            State = LaunchState.Requested,
            Ended = null,
            Resumes = asked.Resumes,
            RequestedAt = w.Slice.Clock.GetUtcNow(),
            Sequence = 2,
        });

        w.Slice.Clock.Advance(TimeSpan.FromMinutes(31));
        _ = await delivery.Pass(Token);

        Assert.Equal(2, (await Requests(w)).Count);
    }

    [Fact]
    public async Task An_automatic_message_that_no_agent_can_ever_take_is_taken_back_once()
    {
        var (w, views, delivery) = await Kept("red-ci");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await delivery.Pass(Token);
        var asked = Assert.Single(await Requests(w));
        views.Rows.Add(Ended(SessionEndReason.Exit) with
        {
            Id = asked.Launch,
            Mode = LaunchMode.Resume,
            State = LaunchState.Failed,
            Code = "SND-LAUNCH-006",
            Message = Refusal,
            Ended = null,
            Resumes = asked.Resumes,
            Sequence = 2,
        });

        w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        var passed = await delivery.Pass(Token);
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        _ = await delivery.Pass(Token);

        Assert.True(passed.IsSuccess, passed.IsError ? passed.Error.Message : null);
        Assert.Equal(CardWakeState.Cancelled, (await w.Wakes.Find(First, Token)).Value!.State);
        _ = Assert.Single(await Said(w), static t => t.StartsWith("Not sent: ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_start_that_keeps_being_refused_is_tried_less_and_less_often()
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var turns = new CardWakeTurns(clock);

        turns.Failed(First);
        clock.Advance(TimeSpan.FromSeconds(31));
        var again = turns.MayAsk(First);
        turns.Failed(First);
        clock.Advance(TimeSpan.FromSeconds(45));
        var early = turns.MayAsk(First);
        clock.Advance(TimeSpan.FromSeconds(16));

        Assert.True(again);
        Assert.False(early);
        Assert.True(turns.MayAsk(First));
    }

    // a message of one source, kept for an agent that ended
    private async Task<(World W, Launches Views, CardWakeDelivery Delivery)> Kept(string source)
    {
        var w = await World.Start(_home.Path);
        var views = new Launches(Ended(SessionEndReason.Exit));
        _ = await w.Wakes.Add(new NewCardWake(_card, First, "h", Line, source) { Launch = _launch.Value }, Token);
        return (w, views, Delivery(w, views));
    }

    // every session asked for starts, and ends as idle before it takes anything
    private static async Task EndEach(World w, Launches views)
    {
        foreach (var asked in (await Requests(w)).Where(a => !views.Rows.Exists(r => r.Id == a.Launch)))
        {
            views.Rows.Add(Ended(SessionEndReason.Idle) with
            {
                Id = asked.Launch,
                Mode = LaunchMode.Resume,
                Resumes = asked.Resumes,
                RequestedAt = w.Slice.Clock.GetUtcNow(),
                Sequence = views.Rows.Count + 1,
            });
        }

        w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
    }

    private static async Task<IReadOnlyList<string>> Said(World w) =>
    [
        .. (await w.Ledger.ReadAfter(0, 1000, Token)).Value
            .Where(static e => string.Equals(e.Envelope.Type, EventTypes.BoardCardReplied, StringComparison.Ordinal))
            .Select(e => w.Slice.Events.Payload<BoardCardReplied>(e).Value.Text),
    ];

    [Fact]
    public async Task A_columns_line_never_brings_back_a_steps_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var views = new Launches(Step(_runLaunch, sequence: 1)) { Runs = [Run(StepRun, "succeeded")] };
        var resume = new CardAgentResume(views, w.Ledger, w.Slice.Events, w.Slice.Held, new OpenRequests(w.Slice.Clock), new OneCard(), w.Old);

        _ = await new CardAgentStarts(resume, w.Wakes, new PassThroughScrubber()).Tell(await StepCard(), new NewCardWake(_card, First, "h", "/review", "column") { MayStart = true }, Token);

        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task A_kept_message_that_no_new_agent_can_take_is_taken_back_once_and_the_card_says_why()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w, boardRepo: null);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: "first words") with { Repo = "web" }, Token);
        var asked = Assert.Single(await Requests(w));
        var ran = Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item };
        first.Views.Launches.Add(ran);
        _ = await waker.Handle(Wake(Second, text: "second words"), Token);
        var resume = (await Requests(w))[1].Launch;
        first.Views.Launches.Add(ran with { Id = resume, Mode = LaunchMode.Resume, State = LaunchState.Failed, Code = "SND-LAUNCH-006", Message = Refusal, Ended = null, Sequence = 2 });
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));

        var passed = await first.Delivery.Pass(Token);
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        var again = await first.Delivery.Pass(Token);

        Assert.True(passed.IsSuccess, passed.IsError ? passed.Error.Message : null);
        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        Assert.NotEqual(CardWakeState.Waiting, (await w.Wakes.Find(Second, Token)).Value!.State);
        var said = (await w.Ledger.ReadAfter(0, 1000, Token)).Value
            .Where(static e => string.Equals(e.Envelope.Type, EventTypes.BoardCardReplied, StringComparison.Ordinal))
            .Select(e => w.Slice.Events.Payload<BoardCardReplied>(e).Value.Text);
        _ = Assert.Single(said, static t => t.StartsWith("Not sent: second words", StringComparison.Ordinal));
    }

    // why: the person can put the repo back in the settings, and then the same conversation goes on; until then nothing is asked, linked or counted
    [Fact]
    public async Task A_resume_of_a_repo_that_is_not_in_the_settings_waits_without_a_request()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: "first words"), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Repo = RepoName.From("app") });
        await Repos(w, "web");

        var told = await waker.Handle(Wake(Second, text: "second words"), Token);
        for (var turn = 0; turn < 5; turn++)
        {
            w.Slice.Clock.Advance(TimeSpan.FromSeconds(31));
            Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        }

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        _ = Assert.Single(await Requests(w));
        _ = Assert.Single(first.Cards.Linked);
        var waiting = Assert.Single((await first.Seat()).Value.Waiting);
        Assert.Contains("isn't in Sindri's settings", waiting.Note, StringComparison.Ordinal);

        await Repos(w, "app", "web");
        w.Slice.Clock.Advance(TimeSpan.FromSeconds(31));
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.Equal((LaunchId?)asked.Launch, (await Requests(w))[^1].Resumes);
    }

    private static async Task Repos(World w, params string[] names)
    {
        var profile = ProfileRules.Check(new SindriProfile(1, "thor", Repos: [.. names.Select(static n => new RepoEntry(n, "/src/" + n))])).Value;
        _ = await w.Slice.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
    }

    // a card's first agent ran and ended, a message asked for it back, a third text joined, and the launch was refused
    private static async Task<(Never First, LaunchId Resume)> RefusedResume(World w)
    {
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: "first words"), Token);
        var asked = Assert.Single(await Requests(w));
        var ran = Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item };
        first.Views.Launches.Add(ran);
        _ = await waker.Handle(Wake(Second, text: "second words"), Token);
        var resume = (await Requests(w))[1].Launch;
        _ = await waker.Handle(Wake(Extra, text: "third words"), Token);
        first.Views.Launches.Add(ran with { Id = resume, Mode = LaunchMode.Resume, State = LaunchState.Failed, Code = "SND-LAUNCH-006", Message = Refusal, Ended = null, Sequence = 2 });
        return (first, resume);
    }
}
