using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.WakeCardAgent;
using Aw.Sindri.Infrastructure.Boards;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A wake of a card whose agent has ended (issue 6030): the old conversation goes on in one new session, and the message goes in once.</summary>
public sealed partial class CardReplyServiceTests
{
    private const string EndedConversation = "0b0b0b0b-0b0b-4b0b-8b0b-0b0b0b0b0b0b";

    [Fact]
    public async Task An_ended_agent_is_resumed_and_the_message_waits_for_the_new_session()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var views = new Launches(Ended(SessionEndReason.Exit));

        var told = await Waker(w, views).Handle(Wake(First), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal(("resumed", "same", asked.Launch.Value), (told.Value.Outcome, told.Value.Conversation, told.Value.Launch));
        Assert.Equal((LaunchMode.Resume, (LaunchId?)_launch, "claude-code"), (asked.Mode, asked.Resumes, asked.Target.Value));
        _ = Assert.NotNull(asked.Card);
        Assert.False(asked.CardKnown);   // nothing says this conversation was started for the card
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(First, Token)).Value!.State);
        Assert.Empty(w.Terminal.Sent);
        Assert.Empty(w.Launcher.Stops);
    }

    [Theory]
    [InlineData(SessionEndReason.Exit, 1)]
    [InlineData(SessionEndReason.Stopped, 0)]
    public async Task A_message_that_waited_for_an_agent_brings_it_back_unless_a_person_stopped_it(SessionEndReason reason, int starts)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await w.Wakes.Add(new NewCardWake(_card, First, "h", Line, "owner") { Launch = _launch.Value }, Token);
        var end = new LaunchEnd(reason, ExitCode: null, w.Slice.Clock.GetUtcNow().AddMinutes(1));

        Assert.True((await Delivery(w, new Launches(Ended(reason) with { Ended = end })).Pass(Token)).IsSuccess);

        Assert.Equal(starts, (await Requests(w)).Count);
    }

    [Fact]
    public async Task Two_wakes_of_an_ended_agent_start_one_session()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = Waker(w, new Launches(Ended(SessionEndReason.Exit)));

        var first = await waker.Handle(Wake(First), Token);
        var second = await waker.Handle(Wake(Second, text: "and then this"), Token);
        var repeated = await waker.Handle(Wake(First), Token);

        var asked = Assert.Single(await Requests(w));
        Assert.Equal(("resumed", "queued", "queued"), (first.Value.Outcome, second.Value.Outcome, repeated.Value.Outcome));
        Assert.Equal(asked.Launch.Value, second.Value.Launch);
    }

    [Fact]
    public async Task The_resumed_session_gets_the_waiting_message_once()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var views = new Launches(Ended(SessionEndReason.Exit));
        _ = await Waker(w, views).Handle(Wake(First), Token);
        var asked = Assert.Single(await Requests(w));

        views.Rows.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Mode = LaunchMode.Resume, Ended = null, OutcomeAt = KnownInstants.Epoch, Sequence = 2 });
        var delivery = Delivery(w, views);
        Assert.True((await delivery.Pass(Token)).IsSuccess);
        Assert.True((await delivery.Pass(Token)).IsSuccess);

        Assert.Equal([Line], w.Terminal.Sent);
        Assert.Equal(asked.Launch.Value, (await w.Wakes.Find(First, Token)).Value!.Launch);
    }

    [Fact]
    public async Task An_agent_Sindri_ended_as_idle_is_stopped_and_then_resumed()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var told = await Waker(w, new Launches(Ended(SessionEndReason.Idle))).Handle(Wake(First), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal("resumed", told.Value.Outcome);
        Assert.Equal([_launch], w.Launcher.Stops);
        Assert.Equal((LaunchId?)_launch, Assert.Single(await Requests(w)).Resumes);
    }

    [Fact]
    public async Task An_idle_agent_whose_old_session_cannot_be_stopped_is_not_resumed()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        w.Launcher.StopError = SindriErrors.NotRunning.With("tmux did not answer");

        var refused = await Waker(w, new Launches(Ended(SessionEndReason.Idle))).Handle(Wake(First), Token);

        Assert.Equal("SND-WAKE-001", refused.Error.Code);
        Assert.True(Kept(refused.Error));
        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task An_idle_agent_that_is_open_in_a_terminal_is_left_alone()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var session = new HostSession(LaunchSessionName.For(_launch), _home.Path, ["claude"], new Dictionary<string, string>(StringComparer.Ordinal));
        w.Host.AttachClient((await w.Host.Start(session, TimeSpan.FromSeconds(1), Token)).Value);

        var refused = await Waker(w, new Launches(Ended(SessionEndReason.Idle))).Handle(Wake(First), Token);

        Assert.Equal("SND-WAKE-001", refused.Error.Code);
        Assert.True(Kept(refused.Error));
        Assert.Empty(w.Launcher.Stops);
        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task Two_wakes_at_the_same_moment_start_one_agent_and_both_texts_reach_it()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var views = new Launches(Ended(SessionEndReason.Idle));
        var waker = Waker(w, views);

        var told = await Task.WhenAll(waker.Handle(Wake(First), Token).AsTask(), waker.Handle(Wake(Second, text: "and then this"), Token).AsTask());

        Assert.All(told, static t => Assert.True(t.IsSuccess, t.IsError ? t.Error.Message : null));
        var asked = Assert.Single(await Requests(w));
        views.Rows.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Mode = LaunchMode.Resume, Ended = null, Sequence = 2 });
        var delivery = Delivery(w, views);
        Assert.True((await delivery.Pass(Token)).IsSuccess);
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        w.Files.EndTurn(asked.Launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await delivery.Pass(Token)).IsSuccess);
        Assert.Equal(["and then this", Line], w.Terminal.Sent.Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData(SessionEndReason.Lost)]
    public async Task An_agent_with_no_proven_end_is_not_brought_back(SessionEndReason reason)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await Waker(w, new Launches(Ended(reason))).Handle(Wake(First), Token);

        Assert.Equal("SND-WAKE-001", refused.Error.Code);
        Assert.Empty(await Requests(w));
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(First, Token)).Value!.State);
    }

    [Fact]
    public async Task A_linked_session_Sindri_did_not_start_keeps_an_ended_one_from_being_resumed()
    {
        var w = await World.Start(_home.Path);
        var views = new Launches(Ended(SessionEndReason.Exit));
        var detail = (await new OneCard().Get(_card, Token)).Value!;
        var card = detail with { Links = [.. detail.Links, detail.Links[0] with { Reference = "claude-code:11111111-1111-4111-8111-111111111111" }] };
        var resume = new CardAgentResume(views, w.Ledger, w.Slice.Events, w.Slice.Held, new OpenRequests(w.Slice.Clock), new OneCard(), w.Old);

        var found = await resume.Find(card, Token);

        Assert.Null(found.Value);
    }

    [Fact]
    public async Task The_seat_of_an_ended_agent_that_can_go_on_has_the_route_wake()
    {
        var w = await World.Start(_home.Path);
        var views = new Launches(Ended(SessionEndReason.Exit));
        var seats = new CardSeats(new CardReplyTargets(views, null!, null!, null!, w.Terminal, w.Files), w.Wakes, views, w.Files, new CardAgentResume(views, w.Ledger, w.Slice.Events, w.Slice.Held, new OpenRequests(w.Slice.Clock), new OneCard(), w.Old), new CardSeatNotes(new CardAgentResume(views, w.Ledger, w.Slice.Events, w.Slice.Held, new OpenRequests(w.Slice.Clock), new OneCard(), w.Old), new PassThroughScrubber()));

        var seat = (await seats.Read((await new OneCard().Get(_card, Token)).Value!, Token)).Value;

        Assert.Equal(("ended", "wake", true), (seat.State, seat.Route, seat.Resumable));
        Assert.Null(seat.Refusal);
    }

    [Fact]
    public async Task A_persons_message_to_an_agent_that_is_not_proven_gone_is_kept_and_aimed_at_it()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await Waker(w, new Launches(Ended(SessionEndReason.Lost))).Handle(Wake(First), Token);

        Assert.True(Kept(refused.Error));
        Assert.Equal(_launch.Value, (await w.Wakes.Find(First, Token)).Value!.Launch);
    }

    [Fact]
    public async Task A_conversation_that_a_resume_could_not_find_is_not_resumed_again()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var views = new Launches(Ended(SessionEndReason.Exit));
        var waker = Waker(w, views);
        _ = await waker.Handle(Wake(First), Token);
        var asked = Assert.Single(await Requests(w));
        views.Rows.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Mode = LaunchMode.Resume, State = LaunchState.Failed, Code = SindriErrors.LaunchNoSession.Code, Message = "the folder is gone", SessionId = null, Ended = null, Sequence = 2 });

        var again = await waker.Handle(Wake(Second), Token);

        Assert.Equal(SindriErrors.LaunchNoSession.Code, again.Error.Code);
        Assert.Contains("the folder is gone", again.Error.Message, StringComparison.Ordinal);
        Assert.Null((await w.Wakes.Find(Second, Token)).Value);
        _ = Assert.Single(await Requests(w));
    }

    // Through the real launcher: a resumed session reports its turns, so the message waits for one to end.
    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task A_waiting_message_reaches_the_resumed_launch_once_when_its_turn_ends()
    {
        var home = Path.Combine(_home.Path, "launcher");
        _ = Directory.CreateDirectory(home);
        var options = new LauncherOptions(home);
        var files = new LaunchFileStore(options);
        var launcher = new Launcher(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => new FakeSessionHost(), new FakeTerminalViewer(), options, new FakeTimeProvider(KnownInstants.Epoch))
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
        });
        var w = await World.Start(_home.Path, files);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var views = new Launches(Ended(SessionEndReason.Exit));
        _ = await Waker(w, views).Handle(Wake(First), Token);
        var asked = Assert.Single(await Requests(w));

        var resumed = new LaunchRequest(asked.Launch, asked.Item, asked.Target, asked.Mode, Attended: true, home, Instance: null, Worktree: null, Step: null, Run: null, SessionId.From(EndedConversation));
        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(resumed, Token));
        views.Rows.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Mode = LaunchMode.Resume, Ended = null, Sequence = 2 });
        var delivery = Delivery(w, views, files);
        Assert.True((await delivery.Pass(Token)).IsSuccess);
        Assert.True(files.ReportsTurnEnds(asked.Launch));
        Assert.Empty(w.Terminal.SentTo);

        // what the resumed agent's hooks do when the session is ready
        _ = Directory.CreateDirectory(options.LaunchesDirectory);
        await File.WriteAllTextAsync(Path.Combine(options.LaunchesDirectory, LaunchFiles.TurnEndedName(asked.Launch)), string.Empty, Token);
        Assert.True((await delivery.Pass(Token)).IsSuccess);
        Assert.True((await delivery.Pass(Token)).IsSuccess);

        Assert.Equal([asked.Launch], w.Terminal.SentTo);
    }

    [Fact]
    public async Task A_message_kept_for_an_ended_agent_reaches_its_resume_and_never_a_new_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var views = new Launches(Ended(SessionEndReason.Exit));
        _ = await Waker(w, views).Handle(Wake(First), Token);
        var asked = Assert.Single(await Requests(w));
        var another = Ended(SessionEndReason.Exit) with { Id = _runLaunch, SessionId = SessionId.From("0c0c0c0c-0c0c-4c0c-8c0c-0c0c0c0c0c0c"), Ended = null, Sequence = 2 };
        views.Rows.Add(another);

        Assert.True((await Delivery(w, views).Pass(Token)).IsSuccess);
        Assert.Empty(w.Terminal.SentTo);

        views.Rows.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Mode = LaunchMode.Resume, Ended = null, Sequence = 3 });
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));   // past the pause after a refusal
        Assert.True((await Delivery(w, views).Pass(Token)).IsSuccess);

        Assert.Equal([asked.Launch], w.Terminal.SentTo);
    }

    // why: the card links the ended one only, so nothing but the item's launches says that another session is starting or working there
    [Theory]
    [InlineData(LaunchMode.Resume, LaunchState.Requested, EndedConversation)]
    [InlineData(LaunchMode.Open, LaunchState.Started, "0c0c0c0c-0c0c-4c0c-8c0c-0c0c0c0c0c0c")]
    public async Task A_wake_starts_no_agent_beside_one_that_starts_or_works_on_the_item(LaunchMode mode, LaunchState state, string session)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var other = Ended(SessionEndReason.Exit) with { Id = LaunchId.From("LCH-" + new string('c', 32)), Mode = mode, State = state, RequestedAt = w.Slice.Clock.GetUtcNow(), SessionId = SessionId.From(session), Ended = null, Sequence = 2 };

        var refused = await Waker(w, new Launches(Ended(SessionEndReason.Exit), other)).Handle(Wake(First), Token);

        Assert.Equal("SND-WAKE-001", refused.Error.Code);
        Assert.True(Kept(refused.Error));
        Assert.Empty(await Requests(w));
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(First, Token)).Value!.State);
    }

    private sealed partial record World
    {
        public FakeLauncher Launcher { get; } = new();

        public FakeSessionHost Host { get; } = new();

        /// <summary>A real launcher over a real tmux, in place of the fakes.</summary>
        public (ILauncher Launcher, ISessionHost Host)? Real { get; init; }

        public CardOldSession Old => OldWith(new CardAgentProof(Slice.Clock));

        public CardOldSession OldWith(CardAgentProof proof) => new(Real?.Launcher ?? Launcher, Real?.Host ?? Host, proof, Terminals);

        public TerminalInputTimes Terminals => field ??= new TerminalInputTimes(Slice.Clock);
    }

    // why: the end is recorded a moment after the agent ends; a message in that moment goes on to the agent once it is back
    [Fact]
    public async Task A_message_to_an_agent_that_has_just_ended_is_taken_and_brings_it_back()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: "first words"), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Running(asked));
        w.Terminal.Now = TerminalInput.Ended;

        var told = await waker.Handle(Wake(Second, text: "second words"), Token);
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Contains("has ended", told.Value.Note, StringComparison.Ordinal);
        Assert.Equal((LaunchId?)asked.Launch, (await Requests(w))[^1].Resumes);
    }

    // the app opens a card's terminal by the launch's session name, other places by the agent's own id
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_old_session_shown_in_a_terminal_of_the_app_is_not_stopped(bool byName)
    {
        var w = await World.Start(_home.Path);
        using var open = w.Terminals.Watch(new SessionRef(AgentId.From("claude-code"), SessionId.From(byName ? LaunchSessionName.For(_launch) : EndedConversation)));

        var ended = await w.Old.End(Ended(SessionEndReason.Idle), TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.WakeAgentUnreachable.Code, ended.Error.Code);
    }

    private static LaunchRow Ended(SessionEndReason reason) => new(
        _launch, A.FirstItemId, Repo: null, LaunchMode.Open, AgentId.From("claude-code"), "click", LaunchState.Started,
        KnownInstants.Epoch, OutcomeAt: KnownInstants.Epoch, Code: null, Message: null, Stage: null, SessionId.From(EndedConversation), ReportedSessionId: null,
        TabTitle: null, Viewer: null, Late: false, Attach: ["tmux", "attach"], CatalogSource: null, ArgvHash: null, new LaunchEnd(reason, ExitCode: 0, KnownInstants.Epoch),
        new LaunchStep(), Sequence: 1);

    private static CardWakeDelivery Delivery(World w, Launches views, ILaunchFiles? real = null, FakeCardAutomationGate? gate = null)
    {
        gate ??= new FakeCardAutomationGate();
        gate.Put(new BoardCardRow(_card, BoardId.From("brd-1"), "Todo", "Test", IssueKey: null, PrimaryPr: null, HandsOff: false, Version: 1, KnownInstants.Epoch));
        var targets = new CardReplyTargets(views, new InMemoryWorkflowRunStore(w.Slice.Clock), null!, null!, w.Terminal, real ?? w.Files);
        var turns = new CardWakeTurns(w.Slice.Clock);
        var history = new CardWakeHistory(w.Ledger, w.Slice.Events, new PassThroughScrubber(), w.Slice.Held);
        var resume = new CardAgentResume(views, w.Ledger, w.Slice.Events, w.Slice.Held, new OpenRequests(w.Slice.Clock), new OneCard(), w.Old);
        var starts = new CardColumnStarts(targets, new CardAgentStarts(resume, w.Wakes, new PassThroughScrubber()), turns);
        return new CardWakeDelivery(new CardWakePorts(w.Wakes, history, new OneCard(), real ?? w.Files, new CardTerminal(w.Terminal, targets)), targets, turns, w.Slice.Clock,
            columns: new CardColumnLines(gate, new CardHistoryEntries(), w.Wakes, new OneCard(), history, starts));
    }

    private static WakeCardAgentService Waker(World w, Launches views, OneCard? card = null)
    {
        var cards = card ?? new OneCard();
        var gate = new FakeCardAutomationGate();
        gate.Put(new BoardCardRow(_card, BoardId.From("brd-1"), "Todo", "Test", IssueKey: null, PrimaryPr: null, HandsOff: false, Version: 1, KnownInstants.Epoch));
        var targets = new CardReplyTargets(views, new InMemoryWorkflowRunStore(w.Slice.Clock), null!, null!, w.Terminal, w.Files);
        var resume = new CardAgentResume(views, w.Ledger, w.Slice.Events, w.Slice.Held, new OpenRequests(w.Slice.Clock), new OneCard(), w.Old);
        var live = new CardLiveAgent(targets, w.Wakes, Delivery(w, views), views, w.Files, new PassThroughScrubber(), new CardAgentStarts(resume, w.Wakes, new PassThroughScrubber()));
        return new WakeCardAgentService(cards, gate, w.Wakes, new WakeRights(w.Slice.Callers, live), live);
    }

    private static async Task<IReadOnlyList<ItemOpenRequested>> Requests(World w) =>
    [
        .. (await w.Ledger.ReadAfter(0, 1000, Token)).Value
            .Where(static e => string.Equals(e.Envelope.Type, EventTypes.ItemOpenRequested, StringComparison.Ordinal))
            .Select(e => w.Slice.Events.Payload<ItemOpenRequested>(e).Value),
    ];

    /// <summary>The launches view alone, with the rows a test gives it; no workflow run.</summary>
    private sealed class Launches(params LaunchRow[] rows) : IViewReader
    {
        public List<LaunchRow> Rows { get; } = [.. rows];

        public IReadOnlyList<WorkflowRunRow> Runs { get; set; } = [];

        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class => ValueTask.FromResult(Results.Success<IReadOnlyList<TRow>>([.. Rows.OfType<TRow>(), .. Runs.OfType<TRow>()]));

        /// <summary>Runs once, inside the next read of one row.</summary>
        public Func<Task>? Reading { get; set; }

        public async ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class
        {
            if (Reading is { } reading)
            {
                Reading = null;
                await reading().ConfigureAwait(false);
            }

            return Results.Success(Rows.Where(r => string.Equals(r.Id.Value, key, StringComparison.Ordinal)).OfType<TRow>().FirstOrDefault());
        }

        public ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<ProjectorState?>> State(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
