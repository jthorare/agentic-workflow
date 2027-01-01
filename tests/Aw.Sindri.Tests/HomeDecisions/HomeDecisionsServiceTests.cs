using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.HomeDecisions;
using Aw.Sindri.Features.ListHome;
using Aw.Sindri.Infrastructure.Views;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.HomeDecisions;

/// <summary>
/// The 'home-decisions' collector (issue 5250), through the real ledger and the real Home projection: one row per decision across its sources, done for all of them
/// when one answers, kept while a source can't be read, the same after a views rebuild, and linked to a board card only on a fact a board stores.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class HomeDecisionsServiceTests
{
    private const string Pr = "jthorare/agentic-workflow#3120";

    private static readonly string _key = HomeDecisionIdentity.PullRequest("jthorare/agentic-workflow", 3120, "review-requested");
    private static readonly HomeRowId _id = HomeRowId.From("need:" + _key);

    private readonly ViewsHarness _v = new();
    private readonly FakeSource _reviews = new("reviews");
    private readonly FakeSource _boards = new("boards");
    private readonly HomeSourceBoard _board;
    private readonly Testing.PhonePush.FakePhoneSends _phones = new();
    private readonly HomeDecisionsService _service;
    private LeaseGrant? _grant;
    private long _projected;

    public HomeDecisionsServiceTests()
    {
        _board = new HomeSourceBoard(_v.Slice.Clock);
        _service = new HomeDecisionsService([_reviews, _boards], new SqliteHomeView(_v.Views), _v.Views, _v.Progress, _board,
            new HomeDecisionWriter(new HomeRowWriter(_v.Slice.Store, _v.Slice.Events), _phones), _v.Slice.Clock);
        _v.Publish(stalledAt: null);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static HomeSighting See(string source, string? head = "abc123", bool answered = false, HomeCardHint? hint = null) =>
        new(_key, new HomeSurface(source, Pr), HomeRowSamples.Row($"{source}:x"), new HomeDecisionFacts(Head: head), HomeUrgency.Waiting, "Review the PR", Answered: answered, CardHint: hint);

    [Fact]
    public async Task Two_sources_with_one_decision_raise_one_row_and_a_quiet_pass_writes_nothing()
    {
        _reviews.Sightings = [See("reviews")];
        _boards.Sightings = [See("boards")];

        var first = await Tick();
        var second = await Tick();

        Assert.Equal([EventTypes.HomeRowRaised], await Types());
        var row = (await Row())!;
        Assert.Equal(["boards", "reviews"], [.. row.Decision!.Surfaces.Select(static s => s.Source)]);
        Assert.Equal(HomeState.Open, row.State);
        Assert.False(first.Idle);
        Assert.True(second.Idle);
        Assert.Equal(("jthorare/agentic-workflow", 3120), Assert.Single(_phones.Reviews));
    }

    [Fact]
    public async Task A_snoozed_decision_stays_off_Home_until_its_time_and_then_opens_again()
    {
        _reviews.Sightings = [See("reviews")];
        _ = await Tick();
        await Snooze(_v.Slice.Clock.GetUtcNow().AddHours(2));

        _ = await Tick();
        Assert.Equal(HomeState.Snoozed, (await Row())!.State);

        _v.Slice.Clock.Advance(TimeSpan.FromHours(2));
        _ = await Tick();

        var row = (await Row())!;
        Assert.Equal(HomeState.Open, row.State);
        Assert.Null(row.SnoozeUntil);
        Assert.Equal(EventTypes.HomeRowWoke, (await Types())[^1]);
    }

    [Fact]
    public async Task A_snoozed_decision_opens_at_once_when_the_ask_moved()
    {
        _reviews.Sightings = [See("reviews")];
        _ = await Tick();
        await Snooze(_v.Slice.Clock.GetUtcNow().AddDays(1));

        _reviews.Sightings = [See("reviews", head: "def456")];
        _ = await Tick();

        var row = (await Row())!;
        Assert.Equal((HomeState.Open, "def456"), (row.State, row.Decision!.Facts.Head));
        Assert.Equal(4, row.Version);   // raised 1, snoozed 2, woke 3, changed 4
    }

    [Fact]
    public async Task An_answer_on_one_source_makes_the_row_done_for_both_and_a_replay_writes_nothing()
    {
        _reviews.Sightings = [See("reviews")];
        _boards.Sightings = [See("boards")];
        _ = await Tick();

        _reviews.Sightings = [See("reviews", answered: true)];
        _ = await Tick();
        var done = (await Row())!;
        var quiet = await Tick();

        Assert.Equal([EventTypes.HomeRowRaised, EventTypes.HomeRowChanged, EventTypes.HomeRowDone], await Types());
        Assert.Equal((HomeState.Done, 3L), (done.State, done.Version));
        Assert.Equal("reviews", done.Decision!.AnsweredOn);
        _ = Assert.NotNull(done.DoneAt);
        Assert.True(quiet.Idle);

        _reviews.Sightings = [See("reviews")];   // the same blocker shows there again, nothing about it changed
        _ = await Tick();

        Assert.Equal(HomeState.Done, (await Row())!.State);
        Assert.DoesNotContain(EventTypes.HomeRowRevived, await Types(), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_reopened_row_on_Home_has_the_age_of_the_new_ask()
    {
        _reviews.Sightings = [See("reviews")];
        _ = await Tick();
        _reviews.Sightings = [See("reviews", answered: true)];
        _ = await Tick();
        var moved = See("reviews", head: "def456");
        var again = HomeRowSamples.Since.AddDays(4);
        _reviews.Sightings = [moved with { Row = moved.Row with { Since = again } }];

        _ = await Tick();

        var row = (await Row())!;
        Assert.Equal((HomeState.Open, again), (row.State, row.Since));
    }

    [Fact]
    public async Task A_moved_head_reopens_the_answered_row_under_the_same_id()
    {
        _reviews.Sightings = [See("reviews")];
        _boards.Sightings = [See("boards")];
        _ = await Tick();
        _reviews.Sightings = [See("reviews", answered: true)];
        _ = await Tick();

        _reviews.Sightings = [See("reviews", head: "def456")];
        _boards.Sightings = [See("boards", head: "def456")];
        _ = await Tick();

        var row = (await Row())!;
        Assert.Equal((HomeState.Open, 5L), (row.State, row.Version));
        Assert.Equal("def456", row.Decision!.Facts.Head);
        Assert.Null(row.Decision.AnsweredOn);
        Assert.Null(row.DoneAt);
        Assert.Equal([EventTypes.HomeRowRevived, EventTypes.HomeRowChanged], [.. (await Types()).TakeLast(2)]);
    }

    [Fact]
    public async Task A_decision_cleared_and_raised_again_is_answered_again_though_its_versions_start_over()
    {
        for (var round = 0; round < 2; round++)
        {
            _reviews.Sightings = [See("reviews")];
            _ = await Tick();
            _reviews.Sightings = [See("reviews", answered: true)];
            _ = await Tick();
            Assert.Equal(HomeState.Done, (await Row())!.State);

            _reviews.Sightings = [];
            _v.Slice.Clock.Advance(HomeDecisionReconcile.AnsweredKeep);
            _ = await Tick();
            Assert.Null(await Row());
        }
    }

    [Fact]
    public async Task A_source_gets_the_open_decisions_it_reported_and_no_other()
    {
        _reviews.Sightings = [See("reviews")];
        _ = await Tick();
        _ = await Tick();

        Assert.Equal(_id, Assert.Single(_reviews.Held).Id);
        Assert.Empty(_boards.Held);

        _reviews.Sightings = [See("reviews", answered: true)];
        _ = await Tick();
        _ = await Tick();

        Assert.Empty(_reviews.Held);
    }

    [Fact]
    public async Task A_source_that_fails_keeps_its_rows_and_shows_as_unavailable_with_its_last_good_read()
    {
        _reviews.Sightings = [See("reviews")];
        _ = await Tick();
        var good = _v.Slice.Clock.GetUtcNow();

        _reviews.Failure = "GitHub did not answer";
        var pass = await Tick();

        Assert.Equal([EventTypes.HomeRowRaised], await Types());
        Assert.Equal(HomeState.Open, (await Row())!.State);
        Assert.Contains("1 source(s) not read", pass.Summary, StringComparison.Ordinal);
        var health = _board.Current().Single(static s => s.Name == "reviews");
        Assert.Equal(new HomeSourceHealth("reviews", HomeSourceState.Unavailable, good, "GitHub did not answer"), health);
        Assert.Equal(HomeSourceState.Ok, _board.Current().Single(static s => s.Name == "boards").State);
    }

    [Fact]
    public async Task A_source_that_is_no_longer_set_up_keeps_its_decisions_open_and_is_not_counted_as_not_read()
    {
        _reviews.Sightings = [See("reviews")];
        _ = await Tick();
        var good = _v.Slice.Clock.GetUtcNow();

        _reviews.Missing = "aw-meta is not on the PATH";
        var pass = await Tick();
        _v.Slice.Clock.Advance(HomeDecisionReconcile.AnsweredKeep);
        _ = await Tick();

        Assert.Equal([EventTypes.HomeRowRaised], await Types());
        var row = (await Row())!;
        Assert.Equal((HomeState.Open, null), (row.State, row.Decision!.AnsweredOn));
        Assert.Equal("reviews", Assert.Single(row.Decision.Surfaces).Source);
        Assert.DoesNotContain("not read", pass.Summary, StringComparison.Ordinal);
        Assert.Equal(new HomeSourceHealth("reviews", HomeSourceState.NotSetUp, good, "aw-meta is not on the PATH"), _board.Current().Single(static s => s.Name == "reviews"));
    }

    [Fact]
    public async Task A_rebuild_mid_way_writes_nothing_and_ends_with_the_same_row()
    {
        _reviews.Sightings = [See("reviews")];
        _boards.Sightings = [See("boards")];
        _ = await Tick();
        _reviews.Sightings = [See("reviews", answered: true)];
        _ = await Tick();
        var before = (await Row())!;
        var events = await Events();
        var reads = _boards.Reads;

        _ = (await _v.Views.Reset([ViewNames.HomeRows, ViewNames.HomeLinks], ViewSchema.Version, _v.Slice.Clock.GetUtcNow(), events[^1].Sequence, Token)).Value;
        await _v.Apply([events[0]]);   // the fold is back at the raise: the row looks open again
        _projected = events[^1].Sequence;
        _v.Progress.Publish(new ViewsStatus(events[0].Sequence, events[^1].Sequence, _v.Slice.Clock.GetUtcNow(), Rebuilding: true, Stalled: false, StalledAt: null, StalledType: null));
        var midWay = await Run();

        Assert.True(midWay.Idle);
        Assert.Equal(reads, _boards.Reads);
        Assert.Equal(events.Count, (await Events()).Count);

        await _v.Apply([.. events.Skip(1)]);
        _ = (await _v.Views.FinishRebuild(Token)).Value;
        var after = await Run();

        Assert.True(after.Idle);
        var row = (await Row())!;
        Assert.Equal((before.Version, before.State, before.Decision!.Digest, before.Decision.AnsweredOn), (row.Version, row.State, row.Decision!.Digest, row.Decision.AnsweredOn));
        Assert.Equal(events.Count, (await Events()).Count);
    }

    [Fact]
    public async Task A_decision_gets_the_card_a_board_binds_to_its_pull_request_and_none_without_such_a_fact()
    {
        var added = _v.Slice.Events.Entry(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From("crd-1"), BoardId.From("brd-1"), "Review", "Home inbox", IssueKey: null, PrimaryPr: Pr), "board.card.added:crd-1");
        Assert.True((await _v.Slice.Store.Append(added, await Grant(), Token)).IsSuccess);
        await Project();
        _reviews.Sightings = [See("reviews", hint: new HomeCardHint(PrimaryPr: Pr))];

        _ = await Tick();

        Assert.Equal("card:crd-1", (await Row())!.Decision!.Card?.Value);

        _reviews.Sightings = [See("reviews", hint: new HomeCardHint(PrimaryPr: "jthorare/agentic-workflow#1"))];
        var other = HomeDecisionReconcile.Plan(_reviews.Sightings, [], [], _v.Slice.Clock.GetUtcNow());
        Assert.Null(Assert.Single(other.Raised).Row.Decision!.Card);
    }

    [Fact]
    public async Task A_row_raised_without_a_repo_is_scoped_once_through_HomeDecisionsService_and_enforced_by_ListHomeService()
    {
        var untitled = HomeRowSamples.Row("reviews:x") with { Repo = null };
        _reviews.Sightings = [new HomeSighting(_key, new HomeSurface("reviews", Pr), untitled, new HomeDecisionFacts(Head: "abc123"), HomeUrgency.Waiting, "Review the PR")];
        _ = await Tick();
        Assert.Null((await Row())!.Repo);

        // A second surface supplies repo 'demo': HomeRowWriter + HomeProjection backfill it.
        var scoped = untitled with { Repo = RepoName.From("demo") };
        _boards.Sightings = [new HomeSighting(_key, new HomeSurface("boards", Pr), scoped, new HomeDecisionFacts(Head: "abc123"), HomeUrgency.Waiting, "Review the PR")];
        _ = await Tick();
        Assert.Equal("demo", (await Row())!.Repo?.Value);

        // A later sighting reporting another repo never overwrites the already-set Repo boundary.
        var foreign = untitled with { Repo = RepoName.From("other") };
        _reviews.Sightings = [new HomeSighting(_key, new HomeSurface("reviews", Pr), foreign, new HomeDecisionFacts(Head: "def456"), HomeUrgency.Waiting, "Review the PR")];
        _ = await Tick();
        Assert.Equal("demo", (await Row())!.Repo?.Value);

        // ListHomeService enforces HomeSessionCut using that persisted Repo boundary.
        var demoSession = new ListHomeService(new SqliteHomeView(_v.Views), _v.Progress, new FixedCallerContextAccessor(A.Caller().Session().InRepo("demo").Build()), _board);
        var otherSession = new ListHomeService(new SqliteHomeView(_v.Views), _v.Progress, new FixedCallerContextAccessor(A.Caller().Session().InRepo("other").Build()), _board);
        var demoRows = (await demoSession.Handle(new ListHomeRequest(), Token)).Value;
        var otherRows = (await otherSession.Handle(new ListHomeRequest(), Token)).Value;

        Assert.Equal(_id, Assert.Single(demoRows.NeedsYou).Id);
        Assert.Empty(otherRows.NeedsYou);
    }

    private async Task<LeaseGrant> Grant() => _grant ??= await _v.Slice.HoldLease();

    private async Task<ScheduledResult> Run()
    {
        var grant = await Grant();
        _v.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        var result = await _service.Run(new ScheduledRun(grant, _v.Slice.Clock.GetUtcNow()), Token);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        return result.Value;
    }

    // One pass a minute after the last, then the projector's fold of what it wrote.
    private async Task<ScheduledResult> Tick()
    {
        var result = await Run();
        await Project();
        return result;
    }

    private async Task Snooze(DateTimeOffset until)
    {
        var row = (await Row())!;
        var entry = _v.Slice.Events.Entry(EventTypes.HomeRowSnoozed, new HomeRowSnoozed(row.Id, row.Version + 1, until, UnlessReplied: false), "home.row.snoozed:test");
        _ = (await _v.Slice.Store.Append(entry, await Grant(), Token)).Value;
        await Project();
    }

    // The projector's fold of every event the ledger got since the last fold.
    private async Task Project()
    {
        var page = (await Events(all: true)).Where(e => e.Sequence > _projected).ToList();
        if (page.Count > 0)
        {
            await _v.Apply(page);
            _projected = page[^1].Sequence;
        }
    }

    private async Task<HomeRow?> Row() => (await _v.Views.Get<HomeRow>(ViewNames.HomeRows, _id.Value, Token)).Value;

    private async Task<IReadOnlyList<string>> Types() => [.. (await Events()).Select(static e => e.Envelope.Type)];

    private async Task<IReadOnlyList<LedgerEvent>> Events(bool all = false) =>
        [.. (await _v.Slice.Store.ReadAfter(0, 1000, Token)).Value.Where(e => all || e.Envelope.Type.StartsWith("home.", StringComparison.Ordinal))];

    // A decision source a test scripts: its sightings, or a failed read.
    private sealed class FakeSource(string name) : IHomeDecisionSource
    {
        public string Name => name;

        public IReadOnlyList<HomeSighting> Sightings { get; set; } = [];

        public string? Failure { get; set; }

        public string? Missing { get; set; }

        public int Reads { get; private set; }

        public IReadOnlyList<HomeRow> Held { get; private set; } = [];

        public ValueTask<HomeSourceResult> Read(IReadOnlyList<HomeRow> held, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Reads++;
            Held = held;
            return ValueTask.FromResult(
                Missing is { } missing ? HomeSourceResult.NotSetUp(name, missing)
                : Failure is { } reason ? HomeSourceResult.Failed(name, reason)
                : HomeSourceResult.Good(name, Sightings));
        }
    }
}
