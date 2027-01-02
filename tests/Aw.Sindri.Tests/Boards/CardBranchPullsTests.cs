using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A card gets the pull request of its agent's branch without a hand step, and never one that is not its own (issue 6750).</summary>
[Lane(TestLane.Unit)]
public sealed class CardBranchPullsTests
{
    private const string Checkout = "/repos/api";
    private const string Web = "/repos/web";
    private const string Opened = "/repos/.aw/sindri-open-LCH-00000000000000000000000000000007";

    private static readonly PullRepo _repo = new("github.com", "acme", "api");
    private static readonly LaunchId _launch = LaunchId.From("LCH-00000000000000000000000000000007");
    private static readonly string _sha = new('a', 40);

    private readonly FakePullRequests _forge = new(["github.com"]);
    private readonly Tips _tips = new();
    private readonly Launches _launches = new();
    private readonly Sink _log = new();
    private readonly RecordingColumnSkills _columns = new();
    private CardGateRig _rig = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, "In Review")]
    [InlineData(true, "Drafts")]
    public async Task The_pull_request_of_a_steps_branch_shows_on_its_card(bool draft, string column)
    {
        var card = await Card("a", branch: "wf/build/work");
        Open("wf/build/work").Draft = draft;

        await Tick();
        await Tick();

        var row = await _rig.Row(card);
        Assert.Equal(("acme/api#1", column), (row.PrimaryPr, row.Column));
        Assert.Equal(1, _rig.H.Count(EventTypes.BoardCardPrBound));
    }

    [Theory]
    [InlineData("fix/opened-by-hand")]
    [InlineData("sindri/open/LCH-00000000000000000000000000000007/work")]
    public async Task The_pull_request_the_cards_own_agent_opened_shows_on_the_card(string head)
    {
        var card = await Card("a");
        await Seat(card);
        _tips.On = "fix/opened-by-hand";
        _ = Open(head);

        await Tick();

        Assert.Equal("acme/api#1", (await _rig.Row(card)).PrimaryPr);
    }

    [Fact]
    public async Task A_pull_request_that_moves_the_card_to_In_Review_sends_that_columns_skill_once()
    {
        var card = await Card("a", branch: "wf/build/work");
        await SkillOn("In Review", "review");
        _ = Open("wf/build/work");

        await Tick();
        await Tick();

        Assert.Equal((card, "review"), (Assert.Single(_columns.Sent).Card, _columns.Sent[0].Skill));
    }

    [Fact]
    public async Task With_auto_move_off_the_card_says_why_it_stays()
    {
        var card = await Card("a", branch: "wf/build/work", autoMove: false);
        _ = Open("wf/build/work");

        await Tick();

        var row = await _rig.Row(card);
        Assert.Equal(("acme/api#1", "Backlog"), (row.PrimaryPr, row.Column));
        Assert.Equal("Its pull request is open. Auto-move is off for this board, so this card didn't go to In Review.", row.AutoMove?.Text);
    }

    [Theory]
    [InlineData(23.0, "In Review", null)]
    [InlineData(25.0, "Backlog", "Auto-move left this card here: its pull request was opened more than a day ago, so it didn't go to In Review.")]
    [InlineData(null, "Backlog", "Auto-move left this card here: its pull request was opened more than a day ago, so it didn't go to In Review.")]
    public async Task Only_a_pull_request_opened_within_a_day_moves_its_card(double? hoursAgo, string column, string? why)
    {
        var card = await Card("a", branch: "wf/build/work");
        _ = Open("wf/build/work", hoursAgo);

        await Tick();
        await Tick();

        var row = await _rig.Row(card);
        Assert.Equal(("acme/api#1", column), (row.PrimaryPr, row.Column));
        Assert.Equal(why, row.AutoMove?.Text);
    }

    [Fact]
    public async Task A_restart_between_the_link_and_the_move_still_moves_the_card_once()
    {
        var card = await Card("a", branch: "wf/build/work");
        _ = Open("wf/build/work");
        _ = await Assert.ThrowsAsync<IOException>(() => Tick(dies: true));
        await _rig.H.Boards.CatchUp();
        Assert.Equal(("acme/api#1", "Backlog"), ((await _rig.Row(card)).PrimaryPr, (await _rig.Row(card)).Column));

        await Tick();
        await Tick();

        Assert.Equal("In Review", (await _rig.Row(card)).Column);
        Assert.Equal(1, _rig.H.Count(EventTypes.BoardCardMoved));
        Assert.Equal(1, _rig.H.Count(EventTypes.BoardCardPrBound));
    }

    [Fact]
    public async Task A_card_moved_by_hand_after_the_link_is_not_moved_again()
    {
        var card = await Card("a", branch: "wf/build/work");
        _ = Open("wf/build/work");
        _ = await Assert.ThrowsAsync<IOException>(() => Tick(dies: true));
        await _rig.H.Boards.CatchUp();
        _ = (await _rig.H.Cards().Move(new BoardCardMoving(card, "To Do", (await _rig.Row(card)).Version), Token)).Value;

        await Tick();

        Assert.Equal("To Do", (await _rig.Row(card)).Column);
    }

    [Fact]
    public async Task The_pull_request_the_publish_step_opened_is_found_without_a_link_to_its_branch()
    {
        var card = await Card("a", branch: "wf/build/work");
        _ = Open("sindri/" + card.Value);

        await Tick();

        Assert.Equal("acme/api#1", (await _rig.Row(card)).PrimaryPr);
    }

    [Theory]
    [InlineData("release", "release")]
    [InlineData("main", "develop")]
    [InlineData("release", "main")]
    public async Task The_default_branch_and_a_shared_branch_never_give_a_card_a_pull_request(string usual, string head)
    {
        var card = await Card("a", branch: head);
        _forge.DefaultBranches[_repo] = usual;
        _ = Open(head);

        await Tick();

        Assert.Null((await _rig.Row(card)).PrimaryPr);
    }

    [Fact]
    public async Task A_repo_that_turns_Sindri_away_is_said_once_and_the_other_repos_go_on()
    {
        var card = await Card("a", branch: "wf/build/work");
        var second = await _rig.Card("b");
        var other = await _rig.Card("c");
        _rig.H.Boards.Profile(new RepoEntry("api", Checkout), new RepoEntry("web", Web));
        _ = _rig.H.Boards.Tree.Checkout(Web, "git@github.com:acme/web.git");
        _ = (await _rig.H.Cards().Link(new BoardCardLinking(second, BoardCardLinkKind.Branch, "acme/api:wf/other/work"), Token)).Value;
        _ = (await _rig.H.Cards().Link(new BoardCardLinking(other, BoardCardLinkKind.Branch, "acme/web:wf/web/work"), Token)).Value;
        _ = Open("wf/build/work");
        _ = Open("wf/other/work");
        var web = _forge.Add(new PullRepo("github.com", "acme", "web"), "wf/web/work", _sha);
        web.OpenedAt = _rig.H.Boards.Slice.Clock.GetUtcNow();
        _forge.GetFailuresByRepo["acme/api"] = SindriErrors.ForgeRepoRefused.With("403");

        await Tick();

        Assert.Null((await _rig.Row(card)).PrimaryPr);
        Assert.Equal(BoardPr.Format("acme/web", web.Number), (await _rig.Row(other)).PrimaryPr);
        _ = Assert.Single(_log.Lines, static l => l.Contains("acme/api", StringComparison.Ordinal));
    }

    // why ten: the calls must not grow with the cards, and each card costs two ledger writes; fifty took over 10 s on a slow machine
    [Fact]
    public async Task A_board_of_many_cards_asks_the_forge_once_a_tick_and_no_card_waits_a_tick_longer()
    {
        var first = await Card("card-00", branch: "wf/00/work");
        var last = first;
        for (var i = 1; i < 10; i++)
        {
            last = await _rig.Card(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"card-{i:D2}"));
            var branch = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"acme/api:wf/{i:D2}/work");
            _ = (await _rig.H.Cards().Link(new BoardCardLinking(last, BoardCardLinkKind.Branch, branch), Token)).Value;
        }

        _ = Open("wf/00/work");
        _ = Open("wf/09/work");

        await Tick();

        Assert.Equal(("In Review", "In Review"), ((await _rig.Row(first)).Column, (await _rig.Row(last)).Column));
        Assert.Equal(["OpenHeads", "DefaultBranch"], _forge.Calls, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(48)]
    public async Task A_draft_marked_ready_moves_its_card_from_Drafts_to_In_Review_once(int hoursAgo)
    {
        var card = await Card("a", branch: "wf/build/work");
        var pull = Open("wf/build/work", hoursAgo: 1);
        pull.Draft = true;
        await Tick();
        Assert.Equal("Drafts", (await _rig.Row(card)).Column);
        _rig.H.Boards.Slice.Clock.Advance(TimeSpan.FromHours(hoursAgo));
        pull.Draft = false;

        await Tick();
        var version = (await _rig.Row(card)).Version;
        await Tick();

        Assert.Equal(("In Review", version), ((await _rig.Row(card)).Column, (await _rig.Row(card)).Version));
    }

    [Fact]
    public async Task A_draft_found_for_a_card_already_in_Drafts_moves_it_when_it_is_marked_ready()
    {
        var card = await Card("a", branch: "wf/build/work");
        await ByHand(card, "Drafts");
        var pull = Open("wf/build/work", hoursAgo: 48);
        pull.Draft = true;
        await Tick();
        pull.Draft = false;

        await Tick();

        Assert.Equal(("acme/api#1", "In Review"), ((await _rig.Row(card)).PrimaryPr, (await _rig.Row(card)).Column));
    }

    [Theory]
    [InlineData("Backlog")]
    [InlineData("Backlog", "Drafts")]
    public async Task A_card_that_a_person_moved_stays_when_its_draft_is_marked_ready(params string[] moves)
    {
        var card = await Card("a", branch: "wf/build/work");
        var pull = Open("wf/build/work");
        pull.Draft = true;
        await Tick();
        foreach (var column in moves)
        {
            await ByHand(card, column);
        }

        pull.Draft = false;

        await Tick();

        Assert.Equal(moves[^1], (await _rig.Row(card)).Column);
    }

    [Fact]
    public async Task A_draft_of_a_run_that_a_binding_started_never_moves_its_card_from_the_sweep()
    {
        var card = await Card("a", branch: "wf/build/work");
        var run = CardGateRig.Run(1);
        var trigger = "{\"kind\":\"board_binding\",\"cardId\":\"" + card.Value + "\",\"bindingId\":\"bnd_1\",\"bindingRevision\":1,\"cardVersion\":1}";
        await _rig.H.Record(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(run, CardGateRig.Workflow, 1, trigger, "service:host", WorkflowRunMode.Live), "test.run");
        await _rig.H.Record(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(run, "failed", Error: null, "service:host", WorkflowRunMode.Live), "test.run-finished");
        await _rig.H.Boards.CatchUp();
        var pull = Open("wf/build/work");
        _ = (await _rig.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, "acme/api#1", Primary: true, "run " + run.Value), Token)).Value;
        var column = (await _rig.Row(card)).Column;
        pull.Draft = true;
        await Tick();
        pull.Draft = false;

        await Tick();

        Assert.Equal(column, (await _rig.Row(card)).Column);
    }

    [Fact]
    public async Task A_forge_that_is_unavailable_is_asked_once_a_tick_and_fails_the_pass()
    {
        var card = await Card("a", branch: "wf/build/work");
        // why not the helper: it starts a new rig
        _ = (await _rig.H.Cards().Link(new BoardCardLinking(await _rig.Card("b"), BoardCardLinkKind.Branch, "acme/api:wf/other/work"), Token)).Value;
        _ = Open("wf/build/work");
        _forge.GetFailuresByRepo["acme/api"] = SindriErrors.ForgeUnavailable.With("rate limit");

        await Tick(fails: true);

        Assert.Null((await _rig.Row(card)).PrimaryPr);
        Assert.Equal(["OpenHeads"], _forge.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_draft_of_a_run_that_a_person_started_moves_its_card_when_it_is_marked_ready()
    {
        var card = await Card("a", branch: "wf/build/work");
        var run = CardGateRig.Run(1);
        var trigger = "{\"kind\":\"manual\"}";
        await _rig.H.Record(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(run, CardGateRig.Workflow, 1, trigger, "service:host", WorkflowRunMode.Live), "test.run");
        await _rig.H.Record(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(run, "failed", Error: null, "service:host", WorkflowRunMode.Live), "test.run-finished");
        await _rig.H.Boards.CatchUp();
        var pull = Open("wf/build/work");
        _ = (await _rig.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, "acme/api#1", Primary: true, "run " + run.Value), Token)).Value;
        pull.Draft = true;
        await Tick();
        var drafted = (await _rig.Row(card)).Column;
        pull.Draft = false;

        await Tick();

        Assert.Equal(("Drafts", "In Review"), (drafted, (await _rig.Row(card)).Column));
    }

    [Theory]
    [InlineData("stranger/api", "wf/build/work")]
    [InlineData(null, "wf/build/work")]
    [InlineData("acme/api", "another-branch")]
    public async Task A_fork_or_another_branch_is_never_linked(string? headRepo, string head)
    {
        var card = await Card("a", branch: "wf/build/work");
        var pull = Open(head);
        pull.HeadRepo = headRepo;
        pull.HeadUnknown = headRepo is null;

        await Tick();

        Assert.Null((await _rig.Row(card)).PrimaryPr);
    }

    [Fact]
    public async Task A_pull_request_another_card_holds_is_not_taken()
    {
        var card = await Card("a", branch: "wf/build/work");
        var holder = await _rig.Card("b");
        _ = (await _rig.H.Cards().Link(new BoardCardLinking(holder, BoardCardLinkKind.Pr, "acme/api#1", Primary: true), Token)).Value;
        _ = Open("wf/build/work");

        await Tick();

        Assert.Null((await _rig.Row(card)).PrimaryPr);
        Assert.Equal("acme/api#1", (await _rig.Row(holder)).PrimaryPr);
    }

    [Fact]
    public async Task A_link_that_was_replaced_does_not_come_back()
    {
        var card = await Card("a", branch: "wf/build/work");
        _ = Open("wf/build/work");
        await Tick();
        await _rig.H.Record(EventTypes.BoardCardPrBound, new BoardCardPrBound(card, PrimaryPr: null, (await _rig.Row(card)).Version + 1), "test.unbound");
        await _rig.H.Boards.CatchUp();

        await Tick();

        Assert.Null((await _rig.Row(card)).PrimaryPr);
    }

    [Fact]
    public async Task A_card_whose_workflow_runs_is_left_to_the_run()
    {
        var card = await Card("a", branch: "wf/build/work");
        await _rig.H.Record(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(CardGateRig.Run(1), CardGateRig.Workflow, 1, CardGateRig.Trigger(card), "human:cli", WorkflowRunMode.Live), "test.run");
        await _rig.H.Boards.CatchUp();
        _ = Open("wf/build/work");

        await Tick();

        Assert.Null((await _rig.Row(card)).PrimaryPr);
    }

    [Fact]
    public async Task A_hands_off_card_is_left_alone()
    {
        var card = await Card("a", branch: "wf/build/work");
        await _rig.H.Record(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(card, HandsOff: true, (await _rig.Row(card)).Version + 1), "test.hands-off");
        await _rig.H.Boards.CatchUp();
        _ = Open("wf/build/work");

        await Tick();

        Assert.Null((await _rig.Row(card)).PrimaryPr);
        Assert.Empty(_forge.Calls);
    }

    // a pull request on the forge, opened an hour before the sweep unless said otherwise
    private FakePull Open(string head, double? hoursAgo = 1)
    {
        var pull = _forge.Add(_repo, head, _sha);
        pull.OpenedAt = hoursAgo is { } hours ? _rig.H.Boards.Slice.Clock.GetUtcNow().AddHours(-hours) : null;
        return pull;
    }

    private async Task<BoardCardId> Card(string key, string? branch = null, bool autoMove = true)
    {
        _rig = await CardGateRig.Start();
        _rig.H.Boards.Profile(new RepoEntry("api", Checkout));
        _ = _rig.H.Boards.Tree.Checkout(Checkout, "git@github.com:acme/api.git");
        await _rig.H.Record(EventTypes.BoardSettingsUpdated, new BoardSettingsUpdated(BoardCardsHarness.Work, autoMove), "test.auto-move");
        var card = await _rig.Card(key);
        if (branch is not null)
        {
            _ = (await _rig.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Branch, "acme/api:" + branch), Token)).Value;
        }

        return card;
    }

    // the card's own agent: a session link that names a launch with a worktree of its own
    private async Task Seat(BoardCardId card)
    {
        _launches.Add(_launch, RepoName.From("api"), Opened);
        _ = (await _rig.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(_launch)), Token)).Value;
    }

    private async Task ByHand(BoardCardId card, string column)
    {
        using var person = _rig.H.Boards.Human();
        _ = (await _rig.H.Cards().Move(new BoardCardMoving(card, column, (await _rig.Row(card)).Version), Token)).Value;
    }

    private async Task Tick(bool dies = false, bool fails = false)
    {
        await _rig.H.Boards.CatchUp();
        var slice = _rig.H.Boards.Slice;
        var store = new BoardBindings(_rig.H.Boards.Views.Views, slice.Store, slice.Held, slice.Events, new BoardCardsHarness.Folding(_rig.H, lag: 0), _rig.Workflows, slice.Clock);
        var views = _rig.H.Boards.Views.Views;
        var repos = new BoardRepos(slice.Profiles, _rig.H.Boards.Tree, slice.Clock, _rig.H.Boards.Seen);
        var pulls = new CardBranchPulls(
            views, new CardBranches(views, _launches, repos, _tips), new BranchPulls(repos, new FakeForgeRepos().Put(Checkout, _repo).Put(Web, new PullRepo("github.com", "acme", "web")), _forge, slice.Clock), _rig.Gate,
            new CardPullShown(store, dies ? new DiesOnMove(_rig.H.Cards(_rig.Gate)) : _rig.H.Cards(_rig.Gate), slice.Clock),
            new BoardBindingDispatcher(store, _rig.Starter, _rig.H.Cards(_rig.Gate), _rig.Gate, _columns, new CardHistoryEntries()), _log);
        var ran = await pulls.Run(Token);
        Assert.True(ran.IsError == fails, ran.IsError ? ran.Error.Message : "no error");
        await _rig.H.Boards.CatchUp();
    }

    private async Task SkillOn(string column, string skill)
    {
        using var person = _rig.H.Boards.Human();
        var slice = _rig.H.Boards.Slice;
        var store = new BoardBindings(_rig.H.Boards.Views.Views, slice.Store, slice.Held, slice.Events, new BoardCardsHarness.Folding(_rig.H, lag: 0), _rig.Workflows, slice.Clock);
        _ = (await store.Save(new SaveBoardBindingRequest(BoardCardsHarness.Work.Value, column, BoardBindingRules.EventEnter, Workflow: null, Skills: [new BoardColumnSkill(skill)]), Token)).Value;
    }

    // the process ends after the link is written and before the move
    private sealed class DiesOnMove(IBoardCards cards) : IBoardCards
    {
        public ValueTask<Result<BoardCardWritten>> Move(BoardCardMoving move, CancellationToken cancellationToken) => throw new IOException("the process ended");

        public ValueTask<Result<BoardCardWritten>> Link(BoardCardLinking link, CancellationToken cancellationToken) => cards.Link(link, cancellationToken);

        public ValueTask<Result<BoardCardWritten>> Upsert(BoardCardUpsert upsert, CancellationToken cancellationToken) => cards.Upsert(upsert, cancellationToken);

        public ValueTask<Result<BoardCardWritten>> Reopen(BoardCardReopening reopen, CancellationToken cancellationToken) => cards.Reopen(reopen, cancellationToken);

        public ValueTask<Result<IReadOnlyList<BoardCardWritten>>> ReopenReverted(string revertedPr, string revertPr, CancellationToken cancellationToken) => cards.ReopenReverted(revertedPr, revertPr, cancellationToken);

        public ValueTask<Result<BoardCardWritten>> SetHandsOff(BoardCardFlagging flag, CancellationToken cancellationToken) => cards.SetHandsOff(flag, cancellationToken);

        public ValueTask<Result<BoardCardWritten>> SetRemoved(BoardCardArchiving archiving, CancellationToken cancellationToken) => cards.SetRemoved(archiving, cancellationToken);

        public ValueTask<Result<BoardCardDetail?>> Get(BoardCardId card, CancellationToken cancellationToken) => cards.Get(card, cancellationToken);
    }

    private sealed class Sink : ILogger<CardBranchPulls>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Lines.Add(formatter(state, exception));
    }

    private sealed class Tips : IBranchTips
    {
        public string? On { get; set; }

        public ValueTask<string?> Current(string checkout, CancellationToken cancellationToken) => ValueTask.FromResult(string.Equals(checkout, Opened, StringComparison.Ordinal) ? On : null);

        public ValueTask<string?> Tip(string checkout, string branch, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);

        public ValueTask<bool> Contains(string checkout, string tip, string ancestor, CancellationToken cancellationToken) => ValueTask.FromResult(false);

        public ValueTask<bool> OnRemoteBranch(string checkout, string sha, string branch, CancellationToken cancellationToken) => ValueTask.FromResult(false);
    }

    private sealed class Launches : ILaunchViews
    {
        private readonly List<LaunchRow> _rows = [];

        public void Add(LaunchId launch, RepoName repo, string folder) => _rows.Add(new LaunchRow(
            launch, A.FirstItemId, repo, LaunchMode.Open, AgentId.From("claude-code"), "click", LaunchState.Started, KnownInstants.Epoch, OutcomeAt: null, Code: null, Message: null, Stage: null,
            SessionId: null, ReportedSessionId: null, TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null, Ended: null, new LaunchStep(), Sequence: 1)
        { Folder = folder });

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<IReadOnlyList<LaunchRow>>([.. _rows]));

        public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
