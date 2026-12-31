using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A card whose pull request merged goes to Done once, as the forge says (issue 6811).</summary>
[Lane(TestLane.Unit)]
public sealed class CardMergedSweepTests
{
    private const string Checkout = "/repos/api";

    // where the rig puts a new card: the board's first column
    private const string Start = "Backlog";

    private static readonly PullRepo _repo = new("github.com", "acme", "api");

    private readonly FakePullRequests _forge = new(["github.com"]);
    private readonly InMemorySessionSnapshot _sessions = new();
    private readonly ClosedPullMemory _memory = new();
    private readonly HashSet<string> _closedIssues = new(StringComparer.Ordinal);
    private CardGateRig _rig = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private DateTimeOffset Now => _rig.H.Boards.Slice.Clock.GetUtcNow();

    private int Reads => _forge.Calls.Count(static c => string.Equals(c, "Ending", StringComparison.Ordinal));

    [Fact]
    public async Task A_card_whose_pull_request_merged_goes_to_done_and_the_forge_is_asked_once()
    {
        var card = await Card();
        Merge(7, Now.AddHours(-1));

        await Tick();
        await Tick();

        Assert.Equal("Done", (await _rig.Row(card)).Column);
        Assert.Equal((1, 1), (_rig.H.Count(EventTypes.BoardCardMoved), Reads));
    }

    [Fact]
    public async Task A_pull_request_in_the_open_list_costs_no_read()
    {
        var card = await Card();

        await Tick();

        Assert.Equal((Start, 0), ((await _rig.Row(card)).Column, Reads));
    }

    [Fact]
    public async Task A_closed_pull_request_is_read_once_and_again_only_after_it_was_open_again()
    {
        var card = await Card();
        var pull = _forge.Pulls[0];
        pull.State = PullState.Closed;

        await Tick();
        await Tick();

        Assert.Equal((Start, 1), ((await _rig.Row(card)).Column, Reads));

        pull.State = PullState.Open;
        await Tick();
        Merge(7, Now);
        await Tick();

        Assert.Equal(("Done", 2), ((await _rig.Row(card)).Column, Reads));
    }

    [Fact]
    public async Task A_closed_one_writes_no_line_and_is_read_again_after_an_hour()
    {
        _ = await Card();
        _forge.Pulls[0].State = PullState.Closed;

        await Tick();
        _rig.H.Boards.Slice.Clock.Advance(TimeSpan.FromHours(1));
        await Tick();

        Assert.Equal((2, 0), (Reads, _rig.H.Count(EventTypes.BoardPrClosed)));
    }

    [Fact]
    public async Task The_merge_line_releases_no_worktree()
    {
        _ = await Card();
        var tree = A.Worktree("a");
        await _rig.H.Record(EventTypes.WorktreeTracked, new WorktreeTracked(tree, "acme/api", "/w/a", "feat/7", Session: null, Card: null, "acme/api#7"), "test.tree");
        Merge(7, Now.AddHours(-1));

        await Tick();

        Assert.Equal(1, _rig.H.Count(EventTypes.BoardPrClosed));
        Assert.False((await _rig.H.Boards.Views.Views.Get<WorktreeRow>(ViewNames.Worktrees, tree.Value, Token)).Value!.Reclaimable);
    }

    [Theory]
    [InlineData(false, "Done")]
    [InlineData(true, Start)]
    public async Task A_closed_issue_waits_for_the_cards_open_pull_request(bool open, string column)
    {
        var card = await Card();
        var issue = (await _rig.H.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local("i"), "Issue", "GH-9"), Token)).Value.Card.Id;
        _ = _forge.Add(_repo, 9, "feat/9", new string('a', 40));
        _ = (await _rig.H.Cards().Link(new BoardCardLinking(issue, BoardCardLinkKind.Pr, "acme/api#9", Primary: true), Token)).Value;
        _forge.Pulls[1].State = open ? PullState.Open : PullState.Closed;
        _ = _closedIssues.Add("GH-9");

        await Tick();

        Assert.Equal(column, (await _rig.Row(issue)).Column);
        Assert.Equal(Start, (await _rig.Row(card)).Column);
    }

    [Fact]
    public async Task A_list_that_could_not_be_read_proves_nothing()
    {
        var card = await Card();
        Merge(7, Now.AddHours(-1));
        _forge.GetFailuresByRepo["acme/api"] = SindriErrors.ForgeUnavailable.With("down");

        await Tick(fails: true);

        Assert.Equal((Start, 0), ((await _rig.Row(card)).Column, Reads));
    }

    [Fact]
    public async Task With_auto_move_off_the_card_says_why_it_stays_and_says_it_once()
    {
        var card = await Card(autoMove: false);
        Merge(7, Now.AddHours(-1));

        await Tick();
        await Tick();

        var row = await _rig.Row(card);
        Assert.Equal((Start, BoardAutoMoveReasons.PullRequestMerged), (row.Column, row.AutoMove?.Reason));
        Assert.Equal(1, _rig.H.Count(EventTypes.BoardBindingSettled));
    }

    [Fact]
    public async Task A_second_pull_request_that_is_open_keeps_the_card()
    {
        var card = await Card();
        _ = _forge.Add(_repo, 8, "feat/8", new string('a', 40));
        _ = (await _rig.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, "acme/api#8"), Token)).Value;
        Merge(7, Now.AddHours(-1));

        await Tick();

        Assert.Equal(Start, (await _rig.Row(card)).Column);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_card_a_person_moved_back_out_of_done_stays(bool merged)
    {
        var card = await Card();
        await Finish(card, merged);
        await Tick();
        Assert.Equal("Done", (await _rig.Row(card)).Column);

        await PersonMoves(card, "In Progress");
        await Tick();
        await Tick();

        Assert.Equal("In Progress", (await _rig.Row(card)).Column);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_move_by_a_person_before_the_card_was_finished_says_nothing(bool merged)
    {
        var card = await Card();
        await PersonMoves(card, "In Progress");
        await Finish(card, merged);

        await Tick();

        Assert.Equal("Done", (await _rig.Row(card)).Column);
    }

    [Fact]
    public async Task A_card_a_person_moved_after_the_merge_stays()
    {
        var card = await Card();
        Merge(7, Now);
        _rig.H.Boards.Slice.Clock.Advance(TimeSpan.FromMinutes(2));
        await PersonMoves(card, "In Progress");
        _rig.H.Boards.Slice.Clock.Advance(TimeSpan.FromMinutes(3));

        await Tick();

        Assert.Equal("In Progress", (await _rig.Row(card)).Column);
    }

    [Fact]
    public async Task A_pull_request_that_cannot_be_read_keeps_only_its_own_card()
    {
        var card = await Card();
        var other = await _rig.Card("b");
        _ = (await _rig.H.Cards().Link(new BoardCardLinking(other, BoardCardLinkKind.Pr, "acme/api#404", Primary: true), Token)).Value;
        Merge(7, Now);

        await Tick(fails: true);
        await Tick();

        Assert.Equal(("Done", Start, 2), ((await _rig.Row(card)).Column, (await _rig.Row(other)).Column, Reads));
    }

    // by its merged pull request, or by its closed issue with the pull request closed
    private async Task Finish(BoardCardId card, bool merged)
    {
        _rig.H.Boards.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        if (merged)
        {
            Merge(7, Now);
            return;
        }

        _ = (await _rig.H.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local("a"), "Card a", "GH-9"), Token)).Value;
        Assert.Equal("GH-9", (await _rig.Row(card)).IssueKey);
        _forge.Pulls[0].State = PullState.Closed;
        _ = _closedIssues.Add("GH-9");
    }

    private async Task PersonMoves(BoardCardId card, string column)
    {
        await _rig.H.Boards.CatchUp();
        using var person = _rig.H.Boards.Human();
        _ = (await _rig.H.Cards().Move(new BoardCardMoving(card, column, (await _rig.Row(card)).Version), Token)).Value;
    }

    [Fact]
    public async Task One_tick_reads_ten_pull_requests_and_the_rest_follow()
    {
        _ = await Card();
        Merge(7, Now.AddHours(-1));
        for (var n = 100; n < 124; n++)
        {
            var number = n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var more = await _rig.Card("m" + number);
            _ = _forge.Add(_repo, n, "feat/" + number, new string('a', 40));
            _ = (await _rig.H.Cards().Link(new BoardCardLinking(more, BoardCardLinkKind.Pr, "acme/api#" + number, Primary: true), Token)).Value;
            Merge(n, Now.AddHours(-1));
        }

        await Tick();

        Assert.Equal((10, 10), (Reads, _rig.H.Count(EventTypes.BoardCardMoved)));

        await Tick();
        await Tick();
        await Tick();

        // nothing starts from these moves: the sweep has no binding dispatcher
        Assert.Equal((25, 25), (Reads, _rig.H.Count(EventTypes.BoardCardMoved)));
    }

    private void Merge(int number, DateTimeOffset at)
    {
        var pull = _forge.Pulls.Single(p => p.Number == number);
        (pull.State, pull.EndedAt) = (PullState.Merged, at);
    }

    private async Task<BoardCardId> Card(bool autoMove = true)
    {
        _rig = await CardGateRig.Start();
        _rig.H.Boards.Profile(new RepoEntry("api", Checkout));
        _ = _rig.H.Boards.Tree.Checkout(Checkout, "git@github.com:acme/api.git");
        await _rig.H.Record(EventTypes.BoardSettingsUpdated, new BoardSettingsUpdated(BoardCardsHarness.Work, autoMove), "test.auto-move");
        _ = _forge.Add(_repo, 7, "feat/7", new string('a', 40));
        var card = await _rig.Card("a");
        _ = (await _rig.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, "acme/api#7", Primary: true), Token)).Value;
        return card;
    }

    private async Task Tick(bool fails = false)
    {
        await _rig.H.Boards.CatchUp();
        var slice = _rig.H.Boards.Slice;
        var views = _rig.H.Boards.Views.Views;
        var store = new BoardBindings(views, slice.Store, slice.Held, slice.Events, new BoardCardsHarness.Folding(_rig.H, lag: 0), _rig.Workflows, slice.Clock);
        _sessions.Publish(new SessionSnapshot([], [], [], slice.Clock.GetUtcNow()));
        var repos = new BoardRepos(slice.Profiles, _rig.H.Boards.Tree, slice.Clock, _rig.H.Boards.Seen);
        var finder = new BranchPulls(repos, new FakeForgeRepos().Put(Checkout, _repo), _forge, slice.Clock);
        // why no context source: an install without one must move its cards too
        var resting = new BoardRestingCards(views, new FakeOpenPrIndex().Untrusted(), _rig.Runs, _sessions, slice.Clock);
        var sweep = new BoardClosedIssueSweep(views, new Issues(_closedIssues), _rig.H.Cards(_rig.Gate), _rig.Gate, resting, new MergedCards(store, finder, _forge, _sessions, slice.Clock, _memory));
        var ran = await sweep.Run(Token);
        Assert.Equal(fails, ran.IsError);
        await _rig.H.Boards.CatchUp();
    }

    private sealed class Issues(IReadOnlySet<string> closed) : IClosedIssueIndex
    {
        public ValueTask<Kernel.Result<IReadOnlySet<string>>> Closed(IReadOnlyList<BoardIssueRef> issues, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Kernel.Results.Success<IReadOnlySet<string>>(new HashSet<string>(issues.Select(static i => i.Key).Where(closed.Contains), StringComparer.Ordinal)));
    }
}
