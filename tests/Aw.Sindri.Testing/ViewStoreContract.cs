using Aw.Kernel.Events;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Items.Vocabulary;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Requests;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Core.Views;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Aw.Sindri.Testing;

/// <summary>
/// The contract every <see cref="IViewStore"/> (with its <see cref="IViewReader"/>) honours (API spec §2.3): a page
/// folds each event through the projections that handle it, a failing event stops the page there and keeps the events
/// before it, a reset empties the views and the cursor, and rows round-trip through JSON. The reader is also the
/// board's <see cref="IBoardViewReader"/> and the <see cref="IViewLookup"/>.
/// </summary>
public abstract class ViewStoreContract
{
    private const string Put = "fixture.put";
    private const string Fail = "fixture.fail";
    private const string Throw = "fixture.throw";
    private const string PassOver = "fixture.pass-over";
    private const string PutRows = "fixture.rows";
    private const string HitRepo = "hit-repo";
    private static readonly ItemId _hitItem = ItemId.From("ITM-00000000000000000000000000000002");
    private static readonly RequestId _hitRequest = RequestId.From("REQ-00000000000000000000000000000002");
    private static readonly DecisionId _hitDecision = DecisionId.From("DEC-00000000000000000000000000000002");
    private static readonly NeedsYouRowId _hitNeedsYou = NeedsYouRowId.From("failure:service:hit");
    private const string HitHomeRow = "run:hit";
    private const string HitHomeEdge = "hit|blocks|other";
    private const string HitPr = "hit/repo#1";
    private const string HitIssue = "ENG-1";
    private static readonly RepoName _hitRepoName = RepoName.From(HitRepo);
    private static readonly ProjectId _hitProject = ProjectId.From("prj_0" + new string('1', 25));
    private readonly SequentialIdGenerator _ids = new();

    /// <summary>The contract's clock.</summary>
    protected FakeTimeProvider Clock { get; } = new(KnownInstants.Epoch);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A store and its reader over a new, empty file or memory.</summary>
    /// <returns>The store and the reader.</returns>
    protected abstract (IViewStore Store, IViewReader Reader) Create();

    /// <summary>The first Open creates the store (Fresh, cursor 0); the next one finds it.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Open_on_a_new_file_is_fresh()
    {
        var (store, reader) = Create();
        Expect.True((await reader.State(Token)).Value is null);

        var first = (await store.Open(ViewSchema.Version, Token)).Value;
        var second = (await store.Open(ViewSchema.Version, Token)).Value;

        Expect.Equal(new ProjectorState(0, ViewSchema.Version, ProjectedAt: null, Rebuilding: false, StalledAt: null, StalledType: null, Fresh: true), first);
        Expect.True(!second.Fresh);
        Expect.Equal(0L, (await reader.State(Token)).Value?.Cursor);
    }

    /// <summary>Each event goes through every projection that handles it; the cursor and ProjectedAt move to the page's end.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Apply_folds_each_event_through_the_projections_that_handle_it()
    {
        var (store, reader) = Create();
        _ = await store.Open(ViewSchema.Version, Token);
        var at = Clock.GetUtcNow();

        var applied = (await store.Apply([Event(1, Put, "alpha"), Event(2, "other", "x"), Event(3, Put, "beta")], Projections(), at, Token)).Value;

        Expect.True(applied.Stall is null);
        Expect.Equal(3L, applied.State.Cursor);
        Expect.Equal(at, applied.State.ProjectedAt);
        Expect.Sequence(["alpha", "beta"], (await reader.List<ServiceRow>(ViewNames.Services, Token)).Value.Select(r => r.Name.Value));
        Expect.Sequence(["alpha", "beta"], (await reader.List<ServiceRow>(ViewNames.Profile, Token)).Value.Select(r => r.Name.Value));
        Expect.Equal(3L, (await reader.State(Token)).Value?.Cursor);
        var snapshot = (await reader.GetSnapshot<ServiceRow>(ViewNames.Services, "alpha", Token)).Value;
        Expect.Equal("alpha", snapshot.Row?.Name.Value);
        Expect.Equal(3L, snapshot.State?.Cursor);
        Expect.True(snapshot.State is { Rebuilding: false, StalledAt: null });
    }

    /// <summary>GetSnapshot returns the row together with the rebuilding projector state from the same read snapshot.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task GetSnapshot_returns_row_and_state_from_the_same_snapshot()
    {
        var (store, reader) = Create();
        var missing = (await reader.GetSnapshot<ServiceRow>(ViewNames.Services, "alpha", Token)).Value;
        Expect.True(missing.Row is null && missing.State is null);

        _ = await store.Open(ViewSchema.Version, Token);
        _ = await store.Reset([ViewNames.Services], ViewSchema.Version, Clock.GetUtcNow(), 1, Token);
        _ = await store.Apply([Event(1, Put, "alpha")], Projections(), Clock.GetUtcNow(), Token);

        var duringRebuild = (await reader.GetSnapshot<ServiceRow>(ViewNames.Services, "alpha", Token)).Value;
        Expect.Equal("alpha", duringRebuild.Row?.Name.Value);
        Expect.True(duringRebuild.State is { Rebuilding: true, Cursor: 1 });

        _ = await store.FinishRebuild(Token);
        var afterRebuild = (await reader.GetSnapshot<ServiceRow>(ViewNames.Services, "alpha", Token)).Value;
        Expect.Equal("alpha", afterRebuild.Row?.Name.Value);
        Expect.True(afterRebuild.State is { Rebuilding: false, Cursor: 1 });
    }

    /// <summary>A failing event stops the page: the events before it stay, its own writes and the later events don't, and the stall is recorded.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_failing_event_stops_the_page_there_and_keeps_the_events_before_it()
    {
        var (store, reader) = Create();
        _ = await store.Open(ViewSchema.Version, Token);

        var applied = (await store.Apply([Event(1, Put, "alpha"), Event(2, Fail, "bad"), Event(3, Put, "beta")], Projections(), Clock.GetUtcNow(), Token)).Value;

        Expect.Equal(new ViewStall(2, Fail, FixtureProjection.Failure.Code, FixtureProjection.Failure.Message), applied.Stall);
        var state = (await reader.State(Token)).Value;
        Expect.Equal(1L, state?.Cursor);
        Expect.Equal(2L, state?.StalledAt);
        Expect.Equal(Fail, state?.StalledType);
        Expect.Sequence(["alpha"], (await reader.List<ServiceRow>(ViewNames.Services, Token)).Value.Select(r => r.Name.Value));
    }

    /// <summary>An event a projection passes over moves the cursor and is reported; one that also fails stalls the page and is not, while the ones before it still are.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_passed_over_event_is_reported_and_the_page_goes_on_but_a_failed_one_is_not()
    {
        var (store, _) = Create();
        _ = await store.Open(ViewSchema.Version, Token);
        IReadOnlyList<IProjection> projections = [new PassingOver(), .. Projections()];

        var clean = (await store.Apply([Event(1, PassOver, "a"), Event(2, Put, "alpha")], projections, Clock.GetUtcNow(), Token)).Value;
        var stalled = (await store.Apply([Event(3, PassOver, "b"), Event(4, Fail, "bad")], projections, Clock.GetUtcNow(), Token)).Value;

        Expect.True(clean.Stall is null);
        Expect.Equal(2L, clean.State.Cursor);
        Expect.Sequence([new ViewSkip(1, PassOver, "fixture: a")], clean.Skipped ?? []);
        Expect.Equal(4L, stalled.Stall?.Sequence);
        Expect.Sequence([new ViewSkip(3, PassOver, "fixture: b")], stalled.Skipped ?? []);
    }

    /// <summary>A reset empties the named views, sets the cursor to 0, clears the stall and marks rebuilding until FinishRebuild.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Reset_empties_the_views_and_the_cursor()
    {
        var (store, reader) = Create();
        _ = await store.Open(ViewSchema.Version, Token);
        _ = await store.Apply([Event(1, Put, "alpha"), Event(2, Fail, "bad")], Projections(), Clock.GetUtcNow(), Token);

        var reset = (await store.Reset(ViewNames.All, ViewSchema.Version + 1, Clock.GetUtcNow(), 7, Token)).Value;

        Expect.True(reset is { Cursor: 0, Rebuilding: true, StalledAt: null, StalledType: null, SchemaVersion: ViewSchema.Version + 1, RebuiltThrough: 7 });
        Expect.Equal(0, (await reader.List<ServiceRow>(ViewNames.Services, Token)).Value.Count);
        Expect.Equal(0, (await reader.List<ServiceRow>(ViewNames.Profile, Token)).Value.Count);
        _ = (await store.FinishRebuild(Token)).Value;
        Expect.True((await reader.State(Token)).Value is { Rebuilding: false, Cursor: 0 });
    }

    /// <summary>A view's mark ends with ':' and its row count (#3883): a reader learns the view is empty without reading a row.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Mark_ends_with_the_row_count()
    {
        var (store, reader) = Create();
        _ = await store.Open(ViewSchema.Version, Token);
        var empty = (await reader.Mark(ViewNames.Services, Token)).Value;

        _ = await store.Apply([Event(1, Put, "alpha"), Event(2, Put, "beta")], Projections(), Clock.GetUtcNow(), Token);
        var two = (await reader.Mark(ViewNames.Services, Token)).Value;

        Expect.True(empty.EndsWith(":0", StringComparison.Ordinal));
        Expect.True(two.EndsWith(":2", StringComparison.Ordinal));
    }

    /// <summary>A view's mark moves when a row is written or the view is emptied, and holds when an event writes nothing to it (#2852).</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Mark_moves_on_a_write_and_on_a_reset_and_holds_without_one()
    {
        var (store, reader) = Create();
        _ = await store.Open(ViewSchema.Version, Token);
        var empty = (await reader.Mark(ViewNames.Services, Token)).Value;

        _ = await store.Apply([Event(1, Put, "alpha")], Projections(), Clock.GetUtcNow(), Token);
        var one = (await reader.Mark(ViewNames.Services, Token)).Value;
        _ = await store.Apply([Event(2, "other", "x")], Projections(), Clock.GetUtcNow(), Token);
        var untouched = (await reader.Mark(ViewNames.Services, Token)).Value;
        _ = await store.Apply([Event(3, Put, "beta")], Projections(), Clock.GetUtcNow(), Token);
        var two = (await reader.Mark(ViewNames.Services, Token)).Value;
        _ = await store.Reset(ViewNames.All, ViewSchema.Version, Clock.GetUtcNow(), 3, Token);
        var cleared = (await reader.Mark(ViewNames.Services, Token)).Value;

        Expect.True(!string.Equals(empty, one, StringComparison.Ordinal));
        Expect.Equal(one, untouched);
        Expect.True(!string.Equals(one, two, StringComparison.Ordinal));
        Expect.True(!string.Equals(two, cleared, StringComparison.Ordinal));
    }

    /// <summary>A row reads back equal to what the projection wrote, nested records, enums and times included.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Rows_round_trip_through_json()
    {
        var (store, reader) = Create();
        _ = await store.Open(ViewSchema.Version, Token);
        var recorded = Event(1, Put, "alpha");

        _ = await store.Apply([recorded], Projections(), Clock.GetUtcNow(), Token);

        Expect.Equal(FixtureProjection.RowFor(recorded), (await reader.Get<ServiceRow>(ViewNames.Services, "alpha", Token)).Value);
        Expect.True((await reader.Get<ServiceRow>(ViewNames.Services, "missing", Token)).Value is null);
    }

    /// <summary>A projection that throws stalls the page like one that returns an error (API spec §2.3).</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_throwing_projection_stalls_like_a_failing_one()
    {
        var (store, reader) = Create();
        _ = await store.Open(ViewSchema.Version, Token);

        var applied = (await store.Apply([Event(1, Put, "alpha"), Event(2, Throw, "boom")], [.. Projections(), new Throwing()], Clock.GetUtcNow(), Token)).Value;

        Expect.Equal(2L, applied.Stall?.Sequence);
        Expect.Equal(SindriErrors.ViewsStalled.Code, applied.Stall?.Code);
        Expect.True((await reader.State(Token)).Value is { Cursor: 1, StalledAt: 2 });
    }

    /// <summary>A range reads the keys strictly between its bounds, in key order, and stops at max (the item timeline's pages).</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Range_returns_keys_between_the_bounds_in_order()
    {
        var (store, reader) = Create();
        _ = await store.Open(ViewSchema.Version, Token);
        _ = await store.Apply([Event(1, Put, "k-03"), Event(2, Put, "k-01"), Event(3, Put, "k-04"), Event(4, Put, "k-02"), Event(5, Put, "l-01")],
            Projections(), Clock.GetUtcNow(), Token);

        async Task<IEnumerable<string>> Keys(string after, string? before, int max) =>
            (await reader.Range<ServiceRow>(ViewNames.Services, after, before, max, Token)).Value.Select(r => r.Name.Value);

        Expect.Sequence(["k-02", "k-03"], await Keys("k-01", "k-04", max: 10));
        Expect.Sequence(["k-01", "k-02"], await Keys("k-", "k-~", max: 2));
        Expect.Sequence(["k-04", "l-01"], await Keys("k-03", before: null, max: 10));
        Expect.True(!(await Keys("l-01", before: null, max: 10)).Any());
    }

    /// <summary>The decisions view is filtered by its indexed columns (state, item, repo), in key order, and a column the view doesn't index is refused.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Decisions_view_filters_by_pending_and_item()
    {
        var (store, reader) = Create();
        _ = await store.Open(ViewSchema.Version, Token);
        var other = ItemId.From("ITM-00000000000000000000000000000002");
        var rows = new Dictionary<string, HumanDecisionRow>(StringComparer.Ordinal)
        {
            ["d1"] = A.Decision().Build(),
            ["d2"] = A.Decision().WithIds(DecisionId.From("DEC-00000000000000000000000000000002"), A.FirstRequestId).About(A.FirstItemId, 2, RepoName.From("agentic-workflow")).Build(),
            ["d3"] = A.Decision().WithIds(DecisionId.From("DEC-00000000000000000000000000000003"), A.FirstRequestId).About(other, 1, RepoName.From("agentic-workflow"))
                .Decided(DecisionOption.From("accept"), "human:ui", Clock.GetUtcNow(), "decision accepted by human:ui").Build(),
        };

        _ = await store.Apply([Event(1, "fixture.decision", "d3"), Event(2, "fixture.decision", "d1"), Event(3, "fixture.decision", "d2")],
            [new PutDecisions(rows)], Clock.GetUtcNow(), Token);

        async Task<IEnumerable<string>> Ids(ViewColumn column, string value) =>
            (await reader.Where<HumanDecisionRow>(ViewNames.Decisions, column, value, Token)).Value.Select(r => r.Id.Value[^1..]);

        Expect.Sequence(["1", "2"], await Ids(ViewColumn.State, "pending"));
        Expect.Sequence(["3"], await Ids(ViewColumn.State, "decided"));
        Expect.Sequence(["2"], await Ids(ViewColumn.Item, A.FirstItemId.Value));
        Expect.Sequence(["2", "3"], await Ids(ViewColumn.Repo, "agentic-workflow"));
        Expect.True(!(await Ids(ViewColumn.State, "voided")).Any());
        Expect.Equal(SindriErrors.InvalidInput.Code, (await reader.Where<HumanDecisionRow>(ViewNames.Decisions, ViewColumn.Kind, "x", Token)).Error.Code);
        Expect.Equal(SindriErrors.InvalidInput.Code, (await reader.Where<ServiceRow>(ViewNames.Services, ViewColumn.State, "x", Token)).Error.Code);
    }

    /// <summary>The same filter inside the page a projection folds sees the page's own earlier writes (the voiding of an item's decisions).</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Where_inside_a_page_sees_the_pages_earlier_writes()
    {
        var (store, reader) = Create();
        _ = await store.Open(ViewSchema.Version, Token);
        var rows = new Dictionary<string, HumanDecisionRow>(StringComparer.Ordinal) { ["d1"] = A.Decision().About(A.FirstItemId, 1, repo: null).Build() };
        var seen = new List<int>();

        _ = await store.Apply([Event(1, "fixture.decision", "d1"), Event(2, "fixture.count", "item")], [new PutDecisions(rows), new CountForItem(seen)], Clock.GetUtcNow(), Token);

        Expect.Sequence([1], seen);
        Expect.Equal(1, (await reader.Where<HumanDecisionRow>(ViewNames.Decisions, ViewColumn.Item, A.FirstItemId.Value, Token)).Value.Count);
    }

    /// <summary>
    /// An event that writes, filters (so its own row must be in the store mid-page) and then fails is undone alone: the filter saw its
    /// row, the earlier event's row stays and its own is gone (#2890: the page's rows are written before the event's savepoint opens).
    /// </summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task An_event_that_filters_its_own_write_and_then_fails_is_undone_alone()
    {
        var (store, reader) = Create();
        _ = await store.Open(ViewSchema.Version, Token);
        var second = DecisionId.From("DEC-00000000000000000000000000000002");
        var rows = new Dictionary<string, HumanDecisionRow>(StringComparer.Ordinal)
        {
            ["d1"] = A.Decision().About(A.FirstItemId, 1, repo: null).Build(),
            ["d2"] = A.Decision().WithIds(second, A.FirstRequestId).About(A.FirstItemId, 2, repo: null).Build(),
        };
        var seen = new List<int>();

        var applied = (await store.Apply([Event(1, "fixture.decision", "d1"), Event(2, "fixture.put-count-fail", "d2")],
            [new PutDecisions(rows), new PutCountFail(rows, seen)], Clock.GetUtcNow(), Token)).Value;

        Expect.Equal(2L, applied.Stall?.Sequence);
        Expect.Sequence([2], seen);
        Expect.Sequence([A.FirstDecisionId.Value], (await reader.Where<HumanDecisionRow>(ViewNames.Decisions, ViewColumn.Item, A.FirstItemId.Value, Token))
            .Value.Select(r => r.Id.Value));
    }

    /// <summary>A row written or deleted earlier in the page reads back as the page left it, inside one event and across events (#2890).</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_row_reads_back_as_the_page_left_it()
    {
        var (store, reader) = Create();
        _ = await store.Open(ViewSchema.Version, Token);
        var seen = new List<string>();

        _ = await store.Apply([Event(1, "fixture.toggle", "a"), Event(2, "fixture.toggle", "a"), Event(3, "fixture.toggle", "a"), Event(4, "fixture.toggle", "b")],
            [new Toggle(seen)], Clock.GetUtcNow(), Token);

        Expect.Sequence(["a:absent:put", "a:present:delete", "a:absent:put", "b:absent:put"], seen);
        Expect.Sequence(["a", "b"], (await reader.List<ServiceRow>(ViewNames.Services, Token)).Value.Select(r => r.Name.Value));
    }

    /// <summary>Every (view, column) pair, for the filter theory.</summary>
    /// <returns>The pairs.</returns>
    public static TheoryData<string, ViewColumn> EveryViewAndColumn()
    {
        var pairs = new TheoryData<string, ViewColumn>();
        foreach (var view in ViewNames.All.Where(static v => !string.Equals(v, ViewNames.Jobs, StringComparison.Ordinal) && !string.Equals(v, ViewNames.Launches, StringComparison.Ordinal)))   // the jobs and launches views' columns are pinned by SqliteJobViewsTests and SqliteLaunchViewsTests
        {
            foreach (var column in Enum.GetValues<ViewColumn>())
            {
                pairs.Add(view, column);
            }
        }

        return pairs;
    }

    /// <summary>
    /// A column <see cref="ViewColumns"/> maps for a view finds exactly the one row of that view whose value matches (real rows, so
    /// the store's own index on the JSON path is what answers); a column it doesn't map, and every column of a view that indexes
    /// none, is refused. The in-memory fake and SQLite's generated columns both follow that one map.
    /// </summary>
    /// <param name="view">A view.</param>
    /// <param name="column">A column.</param>
    /// <returns>The test.</returns>
    [Theory]
    [MemberData(nameof(EveryViewAndColumn))]
    public async Task Where_follows_the_column_map_for_every_view_and_column(string view, ViewColumn column)
    {
        var (store, reader) = Create();
        _ = await store.Open(ViewSchema.Version, Token);
        _ = await store.Apply([Event(1, PutRows, "all")], [new PutRealRows()], Clock.GetUtcNow(), Token);

        if (ViewColumns.JsonPath(view, column) is null)
        {
            Expect.Equal(SindriErrors.InvalidInput.Code, (await reader.Where<ServiceRow>(view, column, "x", Token)).Error.Code);
            return;
        }

        if (_boardViews.Contains(view))
        {
            Expect.Sequence(["hit"], await BoardHits(reader, view, column));
            return;
        }

        var value = column switch
        {
            ViewColumn.Item => string.Equals(view, ViewNames.HomeLinks, StringComparison.Ordinal) ? "hit" : _hitItem.Value,
            ViewColumn.Repo => HitRepo,
            ViewColumn.Kind => string.Equals(view, ViewNames.HomeRows, StringComparison.Ordinal) ? "run-failed" : "failure",
            ViewColumn.State => view switch { ViewNames.Requests => "accepted", ViewNames.Items => "running", ViewNames.HomeRows => "done", _ => "decided" },
            ViewColumn.Reason or ViewColumn.Instance => throw new InvalidOperationException("the launches view's columns are pinned by SqliteLaunchViewsTests"),
            ViewColumn.Board or ViewColumn.HandsOff or ViewColumn.PrimaryPr or ViewColumn.IssueKey or ViewColumn.ProjectId or ViewColumn.Reclaimable or ViewColumn.Card or ViewColumn.Target => throw new InvalidOperationException("only the views.db 0018 and 0019 views index these"),
            _ => throw new ArgumentOutOfRangeException(nameof(column), column, "not a view column"),
        };
        var found = view switch
        {
            ViewNames.Requests => (await reader.Where<RequestRow>(view, column, value, Token)).Value.Select(r => r.Id.Value),
            ViewNames.Decisions => (await reader.Where<HumanDecisionRow>(view, column, value, Token)).Value.Select(r => r.Id.Value),
            ViewNames.NeedsYou => (await reader.Where<NeedsYouRowRecord>(view, column, value, Token)).Value.Select(r => r.Row.Id.Value),
            ViewNames.Items => (await reader.Where<ItemRow>(view, column, value, Token)).Value.Select(r => r.Id.Value),
            ViewNames.HomeRows => (await reader.Where<HomeRow>(view, column, value, Token)).Value.Select(r => r.Id.Value),
            ViewNames.HomeLinks => (await reader.Where<HomeEdge>(view, column, value, Token)).Value.Select(static e => $"{e.From}|{e.To}"),
            _ => throw new InvalidOperationException($"{view} indexes no column"),
        };
        Expect.Sequence([view switch { ViewNames.Requests => _hitRequest.Value, ViewNames.Decisions => _hitDecision.Value, ViewNames.Items => _hitItem.Value, ViewNames.HomeRows => HitHomeRow, ViewNames.HomeLinks => "hit|other", _ => _hitNeedsYou.Value }], found);
    }

    private static readonly HashSet<string> _boardViews = [ViewNames.BoardCards, ViewNames.BoardBindings, ViewNames.SessionLinks, ViewNames.Worktrees, ViewNames.BoardCardHistory, ViewNames.BoardCardReplies, ViewNames.InboxTriage];

    // the views.db 0018 views: the 'hit' row matches every column's value (a boolean column as 1), the 'miss' row none
    private static async Task<IEnumerable<string>> BoardHits(IViewReader reader, string view, ViewColumn column)
    {
        var value = column switch
        {
            ViewColumn.State when string.Equals(view, ViewNames.InboxTriage, StringComparison.Ordinal) => "held",
            ViewColumn.Board => "hit-board",
            ViewColumn.HandsOff or ViewColumn.Reclaimable => "1",
            ViewColumn.PrimaryPr => HitPr,
            ViewColumn.IssueKey => HitIssue,
            ViewColumn.ProjectId => _hitProject.Value,
            ViewColumn.Repo => HitRepo,
            ViewColumn.Card => "hit",
            ViewColumn.Target => "pr:" + HitPr,
            ViewColumn.Item or ViewColumn.State or ViewColumn.Kind or ViewColumn.Reason or ViewColumn.Instance => throw new ArgumentOutOfRangeException(nameof(column), column, "not a views.db 0018 column"),
            _ => throw new ArgumentOutOfRangeException(nameof(column), column, "not a views.db 0018 column"),
        };
        return view switch
        {
            ViewNames.BoardCards => (await reader.Where<BoardCardRow>(view, column, value, Token)).Value.Select(static r => r.Id.Value),
            ViewNames.BoardBindings => (await reader.Where<BoardBindingRow>(view, column, value, Token)).Value.Select(static r => r.Id.Value),
            ViewNames.SessionLinks => (await reader.Where<SessionLinkRow>(view, column, value, Token)).Value.Select(static r => r.Session.Value),
            ViewNames.BoardCardHistory => (await reader.Where<BoardCardHistoryRow>(view, column, value, Token)).Value.Select(static r => r.Card.Value),
            ViewNames.BoardCardReplies => (await reader.Where<BoardCardReplyRow>(view, column, value, Token)).Value.Select(static r => r.Card.Value),
            ViewNames.InboxTriage => (await reader.Where<InboxTriageRow>(view, column, value, Token)).Value.Select(static r => r.Node.Value),
            _ => (await reader.Where<WorktreeRow>(view, column, value, Token)).Value.Select(static r => r.Path["/w/".Length..]),   // the id is A.Worktree(name); the path keeps the name
        };
    }

    private static IReadOnlyList<IProjection> Projections() =>
        [new FixtureProjection(ViewNames.Services, Put), new FixtureProjection(ViewNames.Profile, Put), new FixtureProjection(ViewNames.Services, Fail, fails: true)];

    private LedgerEvent Event(long sequence, string type, string key)
    {
        var context = EventContext.Create("host:sindri", "local", 0, _ids.NewId()).Value;
        Clock.Advance(TimeSpan.FromMilliseconds(1));
        return new LedgerEvent(sequence, 1, context.Envelope(type, """{"n":1}""", Clock, _ids), key, Item: null);
    }

    /// <summary>Puts a row that matches every filter value and one that matches none into each view that indexes columns.</summary>
    private sealed class PutRealRows : IProjection
    {
        // the views.db 0018 views: 'hit' matches every indexed column, 'miss' none
        private static readonly (string View, string Key, object Row)[] _boardRows =
        [
        (ViewNames.BoardCards, "hit", new BoardCardRow(BoardCardId.From("hit"), BoardId.From("hit-board"), "Todo", "t", HitIssue, HitPr, HandsOff: true, 1, KnownInstants.Epoch)),
        (ViewNames.BoardCards, "miss", new BoardCardRow(BoardCardId.From("miss"), BoardId.From("miss-board"), "Todo", "t", "ENG-2", "miss/repo#2", HandsOff: false, 1, KnownInstants.Epoch)),
        (ViewNames.BoardCardReplies, "hit", new BoardCardReplyRow(BoardCardId.From("hit"), BoardReplyId.From("7c9e6679-7425-40de-944b-e07fc1f90ae7"), "human:cli", "LCH-1", "terminal", "target", 1, KnownInstants.Epoch, "yes")),
        (ViewNames.BoardCardReplies, "miss", new BoardCardReplyRow(BoardCardId.From("miss"), BoardReplyId.From("7c9e6679-7425-40de-944b-e07fc1f90ae8"), "human:cli", "LCH-2", "terminal", "target", 2, KnownInstants.Epoch, "no")),
        (ViewNames.BoardBindings, "hit", new BoardBindingRow(BoardBindingId.From("hit"), BoardId.From("hit-board"), "Todo", BoardBindingRules.EventEnter, ActionName: null, Filter: null, WorkflowSlug.From("bug-to-pr"), WorkflowRevision: 1, SpecHash: "sha256:00", Repo: null, InputMap: null, OutcomeDestination: null, Paused: false, Disabled: false, Revision: 1, KnownInstants.Epoch)),
        (ViewNames.BoardBindings, "miss", new BoardBindingRow(BoardBindingId.From("miss"), BoardId.From("miss-board"), "Todo", BoardBindingRules.EventEnter, ActionName: null, Filter: null, WorkflowSlug.From("bug-to-pr"), WorkflowRevision: 1, SpecHash: "sha256:00", Repo: null, InputMap: null, OutcomeDestination: null, Paused: false, Disabled: false, Revision: 1, KnownInstants.Epoch)),
        (ViewNames.SessionLinks, "hit", new SessionLinkRow(SessionId.From("hit"), _hitProject, HitIssue, HitPr, Card: null, KnownInstants.Epoch)),
        (ViewNames.SessionLinks, "miss", new SessionLinkRow(SessionId.From("miss"), ProjectId: null, "ENG-2", "miss/repo#2", Card: null, KnownInstants.Epoch)),
        (ViewNames.Worktrees, "hit", new WorktreeRow(A.Worktree("hit"), HitRepo, "/w/hit", "b", Session: null, Card: null, HitPr, Reclaimable: true, KnownInstants.Epoch)),
        (ViewNames.BoardCardHistory, "hit/1", new BoardCardHistoryRow(BoardCardId.From("hit"), BoardId.From("hit-board"), 1, KnownInstants.Epoch, "human:cli", BoardCardChange.Linked, "pr:" + HitPr)),
        (ViewNames.BoardCardHistory, "miss/2", new BoardCardHistoryRow(BoardCardId.From("miss"), BoardId.From("miss-board"), 2, KnownInstants.Epoch, "human:cli", BoardCardChange.Linked, "pr:miss/repo#2")),
        (ViewNames.InboxTriage, "hit", new InboxTriageRow(WorkflowRunId.From("hit@1:1"), NodeId.From("hit"), Item: null, TriageState.Held, TriageRisk.High, "Push?", ["yes"], AnsweredBy: null, KnownInstants.Epoch)),
        (ViewNames.InboxTriage, "miss", new InboxTriageRow(WorkflowRunId.From("miss@1:1"), NodeId.From("miss"), Item: null, TriageState.Open, TriageRisk.Low, "Style?", ["short"], AnsweredBy: null, KnownInstants.Epoch)),
        (ViewNames.Worktrees, "miss", new WorktreeRow(A.Worktree("miss"), "miss-repo", "/w/miss", "b", Session: null, Card: null, "miss/repo#2", Reclaimable: false, KnownInstants.Epoch)),
        ];

        public IReadOnlyList<string> Views => [ViewNames.Requests, ViewNames.Decisions, ViewNames.NeedsYou, ViewNames.Items, ViewNames.HomeRows, ViewNames.HomeLinks, ViewNames.BoardCards, ViewNames.BoardCardReplies, ViewNames.BoardBindings, ViewNames.SessionLinks, ViewNames.Worktrees, ViewNames.BoardCardHistory, ViewNames.InboxTriage];

        public bool Handles(string eventType) => string.Equals(eventType, PutRows, StringComparison.Ordinal);

        public async ValueTask<Kernel.Result<Kernel.Unit>> Apply(LedgerEvent recorded, IViewRows target, CancellationToken cancellationToken)
        {
            (string View, string Key, object Row)[] rows =
            [
                (ViewNames.Requests, _hitRequest.Value, A.Request().WithIds(_hitRequest, _hitDecision).About(_hitItem, _hitRepoName).InState(RequestState.Accepted).Build()),
                (ViewNames.Requests, A.FirstRequestId.Value, A.Request().About(A.FirstItemId, RepoName.From("miss-repo")).Build()),
                (ViewNames.Decisions, _hitDecision.Value, A.Decision().WithIds(_hitDecision, _hitRequest).About(_hitItem, 1, _hitRepoName)
                    .Decided(DecisionOption.From("accept"), "human:ui", KnownInstants.Epoch, "decision accepted by human:ui").Build()),
                (ViewNames.Decisions, A.FirstDecisionId.Value, A.Decision().About(A.FirstItemId, 1, RepoName.From("miss-repo")).Build()),
                (ViewNames.NeedsYou, _hitNeedsYou.Value, new NeedsYouRowRecord(A.NeedsYouRow().InRepo(_hitRepoName).Build() with { Id = _hitNeedsYou, Kind = NeedsYouKind.Failure, Item = _hitItem }, 1)),
                (ViewNames.NeedsYou, "decision:miss", new NeedsYouRowRecord(A.NeedsYouRow().InRepo(RepoName.From("miss-repo")).Build() with { Item = A.FirstItemId }, 1)),
                (ViewNames.Items, _hitItem.Value, A.Item().WithId(_hitItem).InRepo(_hitRepoName).InState(ItemState.Running, KnownInstants.Epoch).Build()),
                (ViewNames.Items, A.FirstItemId.Value, A.Item().WithId(A.FirstItemId).InRepo(RepoName.From("miss-repo")).InState(ItemState.Queued, KnownInstants.Epoch).Build()),
                (ViewNames.HomeRows, HitHomeRow, HomeRowSamples.Row(HitHomeRow, state: HomeState.Done) with { Kind = HomeKind.RunFailed }),
                (ViewNames.HomeRows, "run:miss", HomeRowSamples.Row("run:miss") with { Kind = HomeKind.Mention }),
                (ViewNames.HomeLinks, HitHomeEdge, new HomeEdge("hit", "other", HomeEdgeKind.Blocks)),
                (ViewNames.HomeLinks, "miss|blocks|other", new HomeEdge("miss", "other", HomeEdgeKind.Blocks)),
                .. _boardRows,
            ];
            foreach (var (view, key, row) in rows)
            {
                var put = await PutRow(target, view, key, row, cancellationToken).ConfigureAwait(false);
                if (put.IsError)
                {
                    return put.Error;
                }
            }

            return Kernel.Unit.Value;
        }

        private static ValueTask<Kernel.Result<Kernel.Unit>> PutRow(IViewRows target, string view, string key, object row, CancellationToken cancellationToken) => row switch
        {
            RequestRow r => target.Put(view, key, r, cancellationToken),
            HumanDecisionRow d => target.Put(view, key, d, cancellationToken),
            NeedsYouRowRecord n => target.Put(view, key, n, cancellationToken),
            ItemRow i => target.Put(view, key, i, cancellationToken),
            HomeRow h => target.Put(view, key, h, cancellationToken),
            HomeEdge e => target.Put(view, key, e, cancellationToken),
            _ => PutBoardRow(target, view, key, row, cancellationToken),
        };

        private static ValueTask<Kernel.Result<Kernel.Unit>> PutBoardRow(IViewRows target, string view, string key, object row, CancellationToken cancellationToken) => row switch
        {
            BoardCardRow c => target.Put(view, key, c, cancellationToken),
            BoardBindingRow bb => target.Put(view, key, bb, cancellationToken),
            SessionLinkRow l => target.Put(view, key, l, cancellationToken),
            WorktreeRow w => target.Put(view, key, w, cancellationToken),
            BoardCardHistoryRow b => target.Put(view, key, b, cancellationToken),
            BoardCardReplyRow p => target.Put(view, key, p, cancellationToken),
            InboxTriageRow t => target.Put(view, key, t, cancellationToken),
            _ => throw new InvalidOperationException("not a row of these views"),
        };
    }

    private sealed class PutDecisions(Dictionary<string, HumanDecisionRow> rows) : IProjection
    {
        public IReadOnlyList<string> Views => [ViewNames.Decisions];

        public bool Handles(string eventType) => string.Equals(eventType, "fixture.decision", StringComparison.Ordinal);

        public ValueTask<Kernel.Result<Kernel.Unit>> Apply(LedgerEvent recorded, IViewRows target, CancellationToken cancellationToken) =>
            target.Put(ViewNames.Decisions, rows[recorded.IdempotencyKey].Id.Value, rows[recorded.IdempotencyKey], cancellationToken);
    }

    private sealed class CountForItem(List<int> seen) : IProjection
    {
        public IReadOnlyList<string> Views => [];

        public bool Handles(string eventType) => string.Equals(eventType, "fixture.count", StringComparison.Ordinal);

        public async ValueTask<Kernel.Result<Kernel.Unit>> Apply(LedgerEvent recorded, IViewRows target, CancellationToken cancellationToken)
        {
            var found = await target.Where<HumanDecisionRow>(ViewNames.Decisions, ViewColumn.Item, A.FirstItemId.Value, cancellationToken).ConfigureAwait(false);
            seen.Add(found.Value.Count);
            return Kernel.Unit.Value;
        }
    }

    /// <summary>Puts the event's decision, counts the item's decisions (so the put must be in the store), then fails.</summary>
    private sealed class PutCountFail(Dictionary<string, HumanDecisionRow> rows, List<int> seen) : IProjection
    {
        public IReadOnlyList<string> Views => [ViewNames.Decisions];

        public bool Handles(string eventType) => string.Equals(eventType, "fixture.put-count-fail", StringComparison.Ordinal);

        public async ValueTask<Kernel.Result<Kernel.Unit>> Apply(LedgerEvent recorded, IViewRows target, CancellationToken cancellationToken)
        {
            var row = rows[recorded.IdempotencyKey];
            _ = (await target.Put(ViewNames.Decisions, row.Id.Value, row, cancellationToken).ConfigureAwait(false)).Value;
            var found = await target.Where<HumanDecisionRow>(ViewNames.Decisions, ViewColumn.Item, A.FirstItemId.Value, cancellationToken).ConfigureAwait(false);
            seen.Add(found.Value.Count);
            return FixtureProjection.Failure;
        }
    }

    /// <summary>Reads the event's service row, deletes it when present and puts it when absent, twice inside the event to read its own write.</summary>
    private sealed class Toggle(List<string> seen) : IProjection
    {
        public IReadOnlyList<string> Views => [ViewNames.Services];

        public bool Handles(string eventType) => string.Equals(eventType, "fixture.toggle", StringComparison.Ordinal);

        public async ValueTask<Kernel.Result<Kernel.Unit>> Apply(LedgerEvent recorded, IViewRows target, CancellationToken cancellationToken)
        {
            var key = recorded.IdempotencyKey;
            var before = (await target.Get<ServiceRow>(ViewNames.Services, key, cancellationToken).ConfigureAwait(false)).Value;
            var done = before is null
                ? await target.Put(ViewNames.Services, key, FixtureProjection.RowFor(recorded), cancellationToken).ConfigureAwait(false)
                : await target.Delete(ViewNames.Services, key, cancellationToken).ConfigureAwait(false);
            var after = (await target.Get<ServiceRow>(ViewNames.Services, key, cancellationToken).ConfigureAwait(false)).Value;
            Expect.True(done.IsSuccess && (after is null) == (before is not null));
            seen.Add($"{key}:{(before is null ? "absent" : "present")}:{(before is null ? "put" : "delete")}");
            return Kernel.Unit.Value;
        }
    }

    /// <summary>Passes over the 'fixture.pass-over' events, and over the failing ones too, which the next projection then fails.</summary>
    private sealed class PassingOver : IProjection
    {
        public IReadOnlyList<string> Views => [];

        public bool Handles(string eventType) => string.Equals(eventType, PassOver, StringComparison.Ordinal) || string.Equals(eventType, Fail, StringComparison.Ordinal);

        public ValueTask<Kernel.Result<Kernel.Unit>> Apply(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
        {
            rows.PassOver(recorded, $"fixture: {recorded.IdempotencyKey}");
            return ValueTask.FromResult<Kernel.Result<Kernel.Unit>>(Kernel.Unit.Value);
        }
    }

    private sealed class Throwing : IProjection
    {
        public IReadOnlyList<string> Views => [ViewNames.Services];

        public bool Handles(string eventType) => string.Equals(eventType, Throw, StringComparison.Ordinal);

        public ValueTask<Kernel.Result<Kernel.Unit>> Apply(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("fixture: the fold threw");
    }
}
