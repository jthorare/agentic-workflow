using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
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
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A card gets the pull request of its agent's branch without a hand step, and never one that is not its own (issue 6750).</summary>
[Lane(TestLane.Unit)]
public sealed class CardBranchPullsTests
{
    private const string Checkout = "/repos/api";
    private const string Opened = "/repos/.aw/sindri-open-LCH-00000000000000000000000000000007";

    private static readonly PullRepo _repo = new("github.com", "acme", "api");
    private static readonly LaunchId _launch = LaunchId.From("LCH-00000000000000000000000000000007");
    private static readonly string _sha = new('a', 40);

    private readonly FakePullRequests _forge = new(["github.com"]);
    private readonly Tips _tips = new();
    private readonly Launches _launches = new();
    private CardGateRig _rig = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, "In Review")]
    [InlineData(true, "Drafts")]
    public async Task The_pull_request_of_a_steps_branch_shows_on_its_card(bool draft, string column)
    {
        var card = await Card("a", branch: "wf/build/work");
        _forge.Add(_repo, "wf/build/work", _sha).Draft = draft;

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
        _ = _forge.Add(_repo, head, _sha);

        await Tick();

        Assert.Equal("acme/api#1", (await _rig.Row(card)).PrimaryPr);
    }

    [Fact]
    public async Task With_auto_move_off_the_card_says_why_it_stays()
    {
        var card = await Card("a", branch: "wf/build/work", autoMove: false);
        _ = _forge.Add(_repo, "wf/build/work", _sha);

        await Tick();

        var row = await _rig.Row(card);
        Assert.Equal(("acme/api#1", "Backlog"), (row.PrimaryPr, row.Column));
        Assert.Equal("Its pull request is open. Auto-move is off for this board, so this card didn't go to In Review.", row.AutoMove?.Text);
    }

    [Theory]
    [InlineData("stranger/api", "wf/build/work")]
    [InlineData(null, "wf/build/work")]
    [InlineData("acme/api", "another-branch")]
    public async Task A_fork_or_another_branch_is_never_linked(string? headRepo, string head)
    {
        var card = await Card("a", branch: "wf/build/work");
        var pull = _forge.Add(_repo, head, _sha);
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
        _ = _forge.Add(_repo, "wf/build/work", _sha);

        await Tick();

        Assert.Null((await _rig.Row(card)).PrimaryPr);
        Assert.Equal("acme/api#1", (await _rig.Row(holder)).PrimaryPr);
    }

    [Fact]
    public async Task A_link_that_was_replaced_does_not_come_back()
    {
        var card = await Card("a", branch: "wf/build/work");
        _ = _forge.Add(_repo, "wf/build/work", _sha);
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
        _ = _forge.Add(_repo, "wf/build/work", _sha);

        await Tick();

        Assert.Null((await _rig.Row(card)).PrimaryPr);
    }

    [Fact]
    public async Task A_hands_off_card_is_left_alone()
    {
        var card = await Card("a", branch: "wf/build/work");
        await _rig.H.Record(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(card, HandsOff: true, (await _rig.Row(card)).Version + 1), "test.hands-off");
        await _rig.H.Boards.CatchUp();
        _ = _forge.Add(_repo, "wf/build/work", _sha);

        await Tick();

        Assert.Null((await _rig.Row(card)).PrimaryPr);
        Assert.Empty(_forge.Calls);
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

    private async Task Tick()
    {
        await _rig.H.Boards.CatchUp();
        var slice = _rig.H.Boards.Slice;
        var store = new BoardBindings(_rig.H.Boards.Views.Views, slice.Store, slice.Held, slice.Events, new BoardCardsHarness.Folding(_rig.H, lag: 0), _rig.Workflows, slice.Clock);
        var views = _rig.H.Boards.Views.Views;
        var repos = new BoardRepos(slice.Profiles, _rig.H.Boards.Tree, slice.Clock, _rig.H.Boards.Seen);
        var pulls = new CardBranchPulls(
            views, new CardBranches(views, _launches, repos, _tips), new BranchPulls(repos, new FakeForgeRepos().Put(Checkout, _repo), _forge), _rig.Gate,
            new CardPullShown(store, _rig.H.Cards(_rig.Gate), slice.Clock), NullLogger<CardBranchPulls>.Instance);
        var ran = await pulls.Run(Token);
        Assert.True(ran.IsSuccess, ran.IsError ? ran.Error.Message : null);
        await _rig.H.Boards.CatchUp();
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
