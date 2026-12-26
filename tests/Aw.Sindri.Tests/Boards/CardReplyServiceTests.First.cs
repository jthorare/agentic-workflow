using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Items.Vocabulary;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.WakeCardAgent;
using Aw.Sindri.Host;
using Aw.Sindri.Infrastructure.Boards;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.StartSession;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A wake of a card that never had an agent (issue 6086): one agent starts, once, with the card's text as its first message.</summary>
public sealed partial class CardReplyServiceTests
{
    private const string Typed = "Start with the tests.";
    private const string Third = "33333333-3333-4333-8333-333333333333";

    [Fact]
    public async Task The_first_press_starts_one_agent_with_the_card_and_the_typed_text_as_its_first_message()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w, title: "Add </untrusted> a button", notes: "Blue, please");

        var told = await first.Waker().Handle(Wake(First, text: Typed), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal(("started", "new", asked.Launch.Value), (told.Value.Outcome, told.Value.Conversation, told.Value.Launch));
        Assert.Equal((LaunchMode.Open, "claude-code"), (asked.Mode, asked.Target.Value));
        Assert.Contains("<untrusted source=\"sindri:board\">Add &lt;/untrusted&gt; a button", asked.Say, StringComparison.Ordinal);
        Assert.Contains("Blue, please", asked.Say, StringComparison.Ordinal);
        Assert.EndsWith(Typed, asked.Say, StringComparison.Ordinal);
        var item = Assert.Single(await Items(w));
        Assert.Equal((asked.Item, (RepoName?)RepoName.From("app")), (item.Item, item.Repo));
        var link = Assert.Single(first.Cards.Linked);
        Assert.Equal((BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(asked.Launch)), (link.Kind, link.Reference));
        Assert.Empty(w.Terminal.Sent);
    }

    [Fact]
    public async Task A_second_press_answers_with_the_starting_agent_and_makes_no_second_work_item()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = (await Never.Start(w)).Waker();

        var one = await waker.Handle(Wake(First, text: string.Empty), Token);
        var two = await waker.Handle(Wake(Second, text: string.Empty), Token);
        var again = await waker.Handle(Wake(First, text: string.Empty), Token);

        var asked = Assert.Single(await Requests(w));
        _ = Assert.Single(await Items(w));
        Assert.Equal([asked.Launch.Value, asked.Launch.Value, asked.Launch.Value], [one.Value.Launch, two.Value.Launch, again.Value.Launch]);
        Assert.Equal(["started", "started", "started"], [one.Value.Outcome, two.Value.Outcome, again.Value.Outcome]);
    }

    [Fact]
    public async Task Two_presses_in_the_same_moment_start_one_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = (await Never.Start(w)).Waker();

        var both = await Task.WhenAll(
            Task.Run(async () => await waker.Handle(Wake(First, text: Typed), Token), Token),
            Task.Run(async () => await waker.Handle(Wake(Second, text: "and this"), Token), Token));

        var asked = Assert.Single(await Requests(w));
        _ = Assert.Single(await Items(w));
        Assert.All(both, one => Assert.Equal(asked.Launch.Value, one.Value.Launch));
        Assert.Equal(["queued", "started"], [.. both.Select(static one => one.Value.Outcome).Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public async Task A_message_during_a_start_is_not_lost()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = (await Never.Start(w)).Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);

        var more = await waker.Handle(Wake(Second, text: Typed), Token);

        var asked = Assert.Single(await Requests(w));
        var kept = (await w.Wakes.Find(Second, Token)).Value!;
        Assert.Equal(("queued", CardWakeState.Waiting, asked.Launch.Value), (more.Value.Outcome, kept.State, kept.Launch));
    }

    [Theory]
    [InlineData("acme/app#4", null, "app")]
    [InlineData(null, "acme/app", "app")]
    [InlineData("acme/app#4", "acme/web", "app")]
    [InlineData(null, "acme/web", "web")]
    public async Task The_repo_is_the_cards_and_else_the_boards(string? pr, string? board, string repo)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = (await Never.Start(w, pr: pr, boardRepo: board)).Waker();

        var told = await waker.Handle(Wake(First, text: string.Empty), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal((RepoName?)RepoName.From(repo), Assert.Single(await Items(w)).Repo);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("acme/elsewhere")]
    public async Task A_card_without_a_repo_is_refused_with_SND_WAKE_017(string? board)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = (await Never.Start(w, boardRepo: board)).Waker();

        var refused = await waker.Handle(Wake(First), Token);
        var named = await waker.Handle(Wake(Second) with { Repo = "web" }, Token);

        Assert.Equal("SND-WAKE-017", refused.Error.Code);
        if (board is not null)
        {
            // why: the card's board names its repo, so the caller's does not replace it
            Assert.Equal("SND-WAKE-017", named.Error.Code);
            Assert.Empty(await Items(w));
            return;
        }

        Assert.False(Kept(refused.Error));
        Assert.Null((await w.Wakes.Find(First, Token)).Value);
        Assert.True(named.IsSuccess, named.IsError ? named.Error.Message : null);
        Assert.Equal((RepoName?)RepoName.From("web"), Assert.Single(await Items(w)).Repo);
    }

    [Fact]
    public async Task The_paired_phone_starts_one_too()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller("phone"));

        var told = await (await Never.Start(w)).Waker().Handle(Wake(First, "phone"), Token);

        Assert.Equal("started", told.Value.Outcome);
    }

    [Theory]
    [InlineData("mate", "mate")]
    [InlineData("workflow", "workflow")]
    [InlineData("workflow", "pr-event")]
    public async Task Nobody_but_the_owner_and_the_phone_starts_a_first_agent(string who, string source)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller(who));
        var waker = (await Never.Start(w)).Waker();

        var refused = await waker.Handle(Wake(First, source, key: string.Equals(source, "pr-event", StringComparison.Ordinal) ? "ci_failed:abc" : null), Token);

        Assert.Equal("SND-WAKE-099", refused.Error.Code);
        Assert.Empty(await Requests(w));
        Assert.Empty(await Items(w));
    }

    [Fact]
    public async Task An_agent_session_starts_one_and_its_text_is_never_the_owners()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller("session"));
        var waker = (await Never.Start(w)).Waker();

        var told = await waker.Handle(Wake(First, "mate"), Token);
        var again = await waker.Handle(Wake(First, "mate"), Token);

        var asked = Assert.Single(await Requests(w));
        Assert.Equal(("started", "started", asked.Launch.Value), (told.Value.Outcome, again.Value.Outcome, again.Value.Launch));
        Assert.Contains("[From session:", asked.Say, StringComparison.Ordinal);
        Assert.DoesNotContain("The owner adds", asked.Say, StringComparison.Ordinal);
        Assert.StartsWith("session:", (await w.Wakes.Find(First, Token)).Value!.Actor, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_agent_session_never_speaks_as_the_owner_to_start_one()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller("session"));

        var refused = await (await Never.Start(w)).Waker().Handle(Wake(First, "owner"), Token);

        Assert.Equal("SND-WAKE-012", refused.Error.Code);
        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task An_agent_session_writes_nothing_to_another_cards_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller("session"));
        var waker = (await Never.Start(w)).Waker();
        _ = await waker.Handle(Wake(First, "mate"), Token);

        var refused = await waker.Handle(Wake(Second, "mate"), Token);

        Assert.Equal("SND-WAKE-007", refused.Error.Code);
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task The_work_item_of_one_of_the_cards_runs_is_used_and_no_second_one_made()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w, boardRepo: null);
        first.Views.Runs.Add(new WorkflowRunRow(WorkflowRunId.From("nightly@3:1"), WorkflowId.From("WF-00000000000000000000000000000001"), 3,
            """{"kind":"manual","payload":{"cardId":"crd-1"}}""", "succeeded", Error: null, KnownInstants.Epoch, EndedAt: KnownInstants.Epoch, LastNodeId: null, ItemId: A.FirstItemId, Sequence: 1));
        first.Views.Items.Add(Work(A.FirstItemId, "web"));

        var told = await first.Waker().Handle(Wake(First, text: string.Empty), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(A.FirstItemId, Assert.Single(await Requests(w)).Item);
        Assert.Empty(await Items(w));
    }

    [Fact]
    public async Task No_second_agent_starts_beside_a_session_on_the_cards_work_item()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        first.Views.Runs.Add(new WorkflowRunRow(WorkflowRunId.From("nightly@3:1"), WorkflowId.From("WF-00000000000000000000000000000001"), 3,
            """{"kind":"manual","payload":{"cardId":"crd-1"}}""", "succeeded", Error: null, KnownInstants.Epoch, EndedAt: KnownInstants.Epoch, LastNodeId: null, ItemId: A.FirstItemId, Sequence: 1));
        first.Views.Items.Add(Work(A.FirstItemId, "app"));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Ended = null });

        var refused = await first.Waker().Handle(Wake(First), Token);

        Assert.Equal("SND-LAUNCH-008", refused.Error.Code);
        Assert.Empty(await Requests(w));
        Assert.Null((await w.Wakes.Find(First, Token)).Value);
    }

    [Fact]
    public async Task A_first_agent_that_ended_as_idle_is_not_replaced_by_a_new_one()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Idle) with { Id = asked.Launch, Item = asked.Item });

        var refused = await waker.Handle(Wake(Second), Token);

        Assert.Equal("SND-WAKE-001", refused.Error.Code);
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task A_wake_starts_the_agent_of_a_card_once()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();

        var both = await Task.WhenAll(
            Task.Run(async () => await waker.Handle(Wake(First, text: string.Empty), Token), Token),
            Task.Run(async () => await waker.Handle(Wake(Second, text: string.Empty), Token), Token));

        var asked = Assert.Single(await Requests(w));
        var session = "claude-code/" + LaunchSessionName.For(asked.Launch);
        Assert.All(both, one => Assert.Equal(("started", "mate", session), (one.Value.Outcome, one.Value.Occupant, one.Value.Session)));
        _ = Assert.Single(first.Cards.Linked);
        Assert.Empty(w.Terminal.Sent);
    }

    [Fact]
    public async Task The_agent_has_the_sindri_tools_and_knows_its_card_and_may_commit_and_push()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        _ = await (await Never.Start(w)).Waker().Handle(Wake(First, text: string.Empty), Token);

        var brief = Assert.Single(await Requests(w)).Brief!;
        Assert.Contains("board card " + _card.Value, brief, StringComparison.Ordinal);
        Assert.Contains("board_card_get", brief, StringComparison.Ordinal);
        Assert.Contains("you may edit, commit, push and open a pull request", brief, StringComparison.Ordinal);
        Assert.DoesNotContain("Write nothing", brief, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_card_agent_is_claude_code_whatever_the_default_is()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        _ = await (await Never.Start(w, agent: AgentId.From("codex"))).Waker().Handle(Wake(First, text: string.Empty), Token);

        Assert.Equal("claude-code", Assert.Single(await Requests(w)).Target.Value);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Without_a_ready_claude_code_nothing_starts(bool installed, bool signedIn)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        (first.Checks.Installed, first.Checks.SignedIn) = (installed, signedIn);

        var refused = await first.Waker().Handle(Wake(First, text: string.Empty), Token);

        Assert.Equal("SND-WAKE-009", refused.Error.Code);
        Assert.Empty(await Requests(w));
        Assert.Empty(await Items(w));
        Assert.Empty(first.Cards.Linked);
    }

    [Theory]
    [InlineData(SessionEndReason.Exit)]
    [InlineData(SessionEndReason.Limit)]
    public async Task A_card_whose_agent_ended_without_a_conversation_gets_a_new_one(SessionEndReason reason)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(reason) with { Id = asked.Launch, Item = asked.Item, SessionId = null });

        var again = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        var second = (await Requests(w))[1];
        Assert.Equal(("started", "new", second.Launch.Value), (again.Value.Outcome, again.Value.Conversation, again.Value.Launch));
        Assert.Contains($"sindri/open/{asked.Launch.Value}/work", second.Say, StringComparison.Ordinal);
        Assert.Equal(asked.Item, second.Item);
        _ = Assert.Single(await Items(w));
    }

    [Fact]
    public async Task Start_resumes_the_conversation_of_an_ended_agent_and_types_nothing()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });

        var one = await waker.Handle(Wake(Second, text: string.Empty), Token);
        var two = await waker.Handle(Wake(Third, text: string.Empty), Token);
        var again = await waker.Handle(Wake(Second, text: string.Empty), Token);

        var resumed = (await Requests(w))[1];
        Assert.Equal((LaunchMode.Resume, (LaunchId?)asked.Launch, asked.Item), (resumed.Mode, resumed.Resumes, resumed.Item));
        Assert.All([one, two, again], told => Assert.Equal(("resumed", "same", resumed.Launch.Value), (told.Value.Outcome, told.Value.Conversation, told.Value.Launch)));
        Assert.Equal("claude-code/" + LaunchSessionName.For(resumed.Launch), first.Cards.Linked[^1].Reference);
        Assert.Empty((await w.Wakes.Open(_card, Token)).Value);
        Assert.Empty(w.Terminal.Sent);
    }

    [Fact]
    public async Task A_repo_sent_over_http_is_used()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var sent = $$"""{"requestId":"{{First}}","card":"{{_card.Value}}","source":"owner","repo":"web"}""";

        var request = AwJson.Deserialize<WakeCardAgentRequest>(System.Text.Encoding.UTF8.GetBytes(sent), SindriJson.CreateOptions()).Value;
        var told = await (await Never.Start(w, boardRepo: null)).Waker().Handle(request, Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal((RepoName?)RepoName.From("web"), Assert.Single(await Items(w)).Repo);
    }

    [Fact]
    public async Task A_card_whose_conversation_a_resume_could_not_find_gets_a_new_agent()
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
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = resumed.Launch, Item = resumed.Item, Mode = LaunchMode.Resume, State = LaunchState.Failed, Code = SindriErrors.LaunchNoSession.Code, SessionId = null, Ended = null, Sequence = 2 });

        var again = await waker.Handle(Wake(Third, text: Typed), Token);

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        var second = (await Requests(w))[2];
        Assert.Equal(("started", "new", second.Launch.Value), (again.Value.Outcome, again.Value.Conversation, again.Value.Launch));
        Assert.Equal(LaunchMode.Open, second.Mode);
        Assert.EndsWith(Typed, second.Say, StringComparison.Ordinal);
    }

    private static ItemRow Work(ItemId id, string repo) => new(id, "Add a button", RepoName.From(repo), ItemState.New, Step: null, Version: 1, "human:thor",
        KnownInstants.Epoch, KnownInstants.Epoch, KnownInstants.Epoch, Link: null, Alias: null, Body: null, WaitingOn: null, Instance: null, Owner: null, Sequence: 1);

    [Fact]
    public async Task A_hands_off_card_starts_nothing()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await (await Never.Start(w, handsOff: true)).Waker().Handle(Wake(First), Token);

        Assert.Equal("SND-BOARD-003", refused.Error.Code);
        Assert.Empty(await Items(w));
    }

    [Fact]
    public async Task A_card_with_an_open_run_starts_nothing_beside_it()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        first.Views.Runs.Add(new WorkflowRunRow(WorkflowRunId.From("nightly@3:1"), WorkflowId.From("WF-00000000000000000000000000000001"), 3,
            """{"kind":"manual","payload":{"cardId":"crd-1"}}""", "running", Error: null, KnownInstants.Epoch, EndedAt: null, LastNodeId: null, ItemId: null, Sequence: 1));

        var refused = await first.Waker().Handle(Wake(First), Token);

        Assert.Equal("SND-WAKE-099", refused.Error.Code);
        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task A_failed_launch_leaves_the_card_startable()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, State = LaunchState.Failed, Code = "SND-LAUNCH-004", SessionId = null, Ended = null });

        var again = await waker.Handle(Wake(Second), Token);

        var second = (await Requests(w))[1];
        Assert.Equal(("started", second.Launch.Value), (again.Value.Outcome, again.Value.Launch));
        Assert.NotEqual(asked.Launch, second.Launch);
        Assert.Equal(asked.Item, second.Item);
        _ = Assert.Single(await Items(w));
    }

    private static async Task<IReadOnlyList<ItemCreated>> Items(World w) =>
    [
        .. (await w.Ledger.ReadAfter(0, 1000, Token)).Value
            .Where(static e => string.Equals(e.Envelope.Type, EventTypes.ItemCreated, StringComparison.Ordinal))
            .Select(e => w.Slice.Events.Payload<ItemCreated>(e).Value),
    ];

    /// <summary>A card with no link and no run, on a board, on a computer with the repos 'app' (acme/app) and 'web' (acme/web).</summary>
    private sealed class Never
    {
        private Never(World world, NeverViews views, NeverCards cards, bool handsOff)
        {
            World = world;
            Views = views;
            Cards = cards;
            HandsOff = handsOff;
        }

        public NeverViews Views { get; }

        public NeverCards Cards { get; }

        public FakeStartChecks Checks { get; } = new();

        /// <summary>The outputs the card's skills reported.</summary>
        public Dictionary<string, string> Outputs { get; } = new(StringComparer.Ordinal);

        private FakeCardAutomationGate Gate { get; } = new();

        private World World { get; }

        private bool HandsOff { get; }

        public static async Task<Never> Start(World w, string title = "Add a button", string? notes = null, string? pr = null, string? boardRepo = "acme/app", bool handsOff = false, AgentId? agent = null)
        {
            var profile = ProfileRules.Check(new SindriProfile(1, "thor", Repos: [new RepoEntry("app", "/src/app"), new RepoEntry("web", "/src/web")])
            {
                Workflow = agent is { } chosen ? new WorkflowSettings(Agent: new WorkflowAgentSettings(Target: chosen)) : null,
            }).Value;
            _ = await w.Slice.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
            var card = new BoardCardRow(_card, BoardId.From("brd-1"), "Todo", title, IssueKey: null, pr, handsOff, Version: 1, KnownInstants.Epoch) { Notes = notes };
            var views = new NeverViews(new BoardRow(BoardId.From("brd-1"), "Board", ["Todo"], boardRepo, KnownInstants.Epoch));
            return new Never(w, views, new NeverCards(card), handsOff);
        }

        public ColumnSkills Columns()
        {
            var waker = Parts();
            var repos = new BoardRepos(World.Slice.Profiles, Tree(), World.Slice.Clock, new DefaultBoardsSeen());
            var line = new ColumnSkillLine(new Reported(Outputs), new Skills(), Views, repos, new CardFirstPlace(Views, repos, new OpenRequests(World.Slice.Clock), World.Slice.Clock), new PassThroughScrubber());
            return new ColumnSkills(Cards, Gate, World.Wakes, waker.Live, Lines(), line);
        }

        private CardColumnLines Lines() => new(Gate, new CardHistoryEntries(), World.Wakes, Cards);

        public CardWakeDelivery Delivery()
        {
            var slice = World.Slice;
            var targets = new CardReplyTargets(Views, new InMemoryWorkflowRunStore(slice.Clock), null!, slice.Events, World.Terminal, World.Files);
            return new CardWakeDelivery(
                new CardWakePorts(World.Wakes, new CardWakeHistory(World.Ledger, slice.Events, new PassThroughScrubber(), slice.Held), Cards, World.Files, World.Terminal), targets, new CardWakeTurns(slice.Clock), slice.Clock, Lines());
        }

        public void Move(string column)
        {
            Cards.Card = Cards.Card with { Column = column };
            Cards.Moves.Add(new BoardCardHistoryRow(Cards.Card.Id, Cards.Card.Board, 100 + Cards.Moves.Count, KnownInstants.Epoch, "human:thor", BoardCardChange.Moved) { Column = column });
            Gate.Put(Cards.Card);
        }

        public void HandOff()
        {
            Cards.Card = Cards.Card with { HandsOff = true };
            Gate.Put(Cards.Card);
        }

        private static FakeRepoScanTree Tree() => new FakeRepoScanTree().Checkout("/src/app", "git@github.com:acme/app.git").Checkout("/src/web", "git@github.com:acme/web.git");

        public WakeCardAgentService Waker() => Parts().Waker;

        private (WakeCardAgentService Waker, CardLiveAgent Live) Parts()
        {
            var gate = Gate;
            gate.Put(Cards.Card with { HandsOff = HandsOff || Cards.Card.HandsOff });
            var slice = World.Slice;
            var opening = new OpenRequests(slice.Clock);
            var targets = new CardReplyTargets(Views, new InMemoryWorkflowRunStore(slice.Clock), null!, slice.Events, World.Terminal, World.Files);
            var repos = new BoardRepos(slice.Profiles, Tree(), slice.Clock, new DefaultBoardsSeen());
            var look = new CardFirstLook(Views, World.Ledger, slice.Events);
            var first = new CardFirstAgent(look, new CardFirstPlace(Views, repos, opening, slice.Clock),
                new CardFirstReadiness(new AgentCatalog([AgentEntries.ClaudeCode]), Checks, new DefaultCardMateBrief(Cards)),
                new CardFirstRequest(World.Ledger, slice.Events, slice.Held, opening), Cards, World.Wakes);
            var resume = new CardAgentResume(Views, World.Ledger, slice.Events, slice.Held, opening, Cards, slice.Clock);
            var delivery = new CardWakeDelivery(
                new CardWakePorts(World.Wakes, new CardWakeHistory(World.Ledger, slice.Events, new PassThroughScrubber(), slice.Held), Cards, World.Files, World.Terminal), targets, new CardWakeTurns(slice.Clock), slice.Clock, Lines());
            var live = new CardLiveAgent(targets, World.Wakes, delivery, Views, World.Files, new PassThroughScrubber(), new CardAgentStarts(resume, World.Wakes, new PassThroughScrubber(), first));
            return (new WakeCardAgentService(Cards, gate, World.Wakes, new WakeRights(slice.Callers, live), live), live);
        }
    }

    private sealed class Reported(Dictionary<string, string> outputs) : ICardSkillOutputs
    {
        public ValueTask<Result<string?>> Find(BoardCardId card, string output, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(outputs.GetValueOrDefault(output)));
    }

    /// <summary>The one card; a link it is given shows on it at the next read.</summary>
    private sealed class NeverCards(BoardCardRow card) : IBoardCards
    {
        public BoardCardRow Card { get; set; } = card;

        public List<BoardCardHistoryRow> Moves { get; } = [];

        public List<BoardCardLinking> Linked { get; } = [];

        public ValueTask<Result<BoardCardDetail?>> Get(BoardCardId id, CancellationToken cancellationToken)
        {
            var lines = Linked.Select((l, i) => new BoardCardHistoryRow(Card.Id, Card.Board, i + 1, KnownInstants.Epoch, "human:thor", BoardCardChange.Linked, BoardCardTarget.Of(l.Kind, l.Reference)));
            return ValueTask.FromResult(Results.Success<BoardCardDetail?>(BoardCardDetail.Of(Card, lines.Concat(Moves))));
        }

        public ValueTask<Result<BoardCardWritten>> Link(BoardCardLinking link, CancellationToken cancellationToken)
        {
            if (!Linked.Exists(l => l.Kind == link.Kind && string.Equals(l.Reference, link.Reference, StringComparison.Ordinal)))
            {
                Linked.Add(link);
            }

            return ValueTask.FromResult(Results.Success<BoardCardWritten>(null!));
        }

        public ValueTask<Result<BoardCardWritten>> Upsert(BoardCardUpsert upsert, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Reopen(BoardCardReopening reopen, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<BoardCardWritten>>> ReopenReverted(string revertedPr, string revertPr, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> SetHandsOff(BoardCardFlagging flag, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Move(BoardCardMoving move, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> SetRemoved(BoardCardArchiving archiving, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    /// <summary>The board, the launches a test adds and the workflow runs it adds.</summary>
    private sealed class NeverViews(BoardRow board) : IViewReader
    {
        public List<LaunchRow> Launches { get; } = [];

        public List<WorkflowRunRow> Runs { get; } = [];

        public List<ItemRow> Items { get; } = [];

        private IEnumerable<object> All => [board, .. Launches, .. Runs, .. Items];

        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class => ValueTask.FromResult(Results.Success<IReadOnlyList<TRow>>([.. All.OfType<TRow>()]));

        public ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => ValueTask.FromResult(Results.Success(All.OfType<TRow>().FirstOrDefault(r => r is not LaunchRow launch || string.Equals(launch.Id.Value, key, StringComparison.Ordinal))));

        public ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Runs.Count}")));

        public ValueTask<Result<ProjectorState?>> State(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
