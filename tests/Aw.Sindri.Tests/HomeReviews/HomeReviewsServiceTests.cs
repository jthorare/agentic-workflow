using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.HomeReviews;
using Aw.Sindri.Features.ListReviews;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.HomeReviews;

/// <summary>
/// The 'home-reviews' collector (home spec §3.2 'review-requested' and 'review-new-commits', A1): a PR in the Reviews list's Waiting on you group raises one row;
/// a PR that leaves the group clears it; new commits after the owner's review change the why chip; with no GitHub connection it keeps its rows and says 'reviews-unavailable'.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class HomeReviewsServiceTests
{
    private const string RowId = "gh:pr:jthorare/agentic-workflow#3120";

    private readonly SliceHarness _h = new();
    private readonly InMemoryHomeView _view = new();
    private readonly FakeReviews _reviews = new();
    private readonly HomeReviewsService _service;
    private LeaseGrant? _grant;
    private long _projected;

    public HomeReviewsServiceTests()
    {
        _service = new HomeReviewsService(_reviews, _view, new HomeRowWriter(_h.Store, _h.Events), new PassThroughScrubber(), _h.Clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Requested_review_raises_row_and_submitted_review_clears_it()
    {
        _reviews.Waiting = [Pull(ReviewWaitingKind.Requested, "review requested", opened: 1, activity: 5)];

        var first = await Tick();
        var again = await Tick();

        var raised = Assert.Single(await Events());
        var row = _h.Events.Payload<HomeRowRaised>(raised).Value.Row;
        Assert.Equal((RowId, HomeKind.ReviewRequested, HomeGroup.NeedsYou), (row.Id.Value, row.Kind, row.Group));
        Assert.Equal(["review requested", "#3120", "ana"], [.. row.Facts.Select(static f => f.Text)]);
        Assert.Equal((HomeReviewRows.Weight, "you"), (row.Rank.Weight, row.WaitsOn));
        Assert.Equal(KnownInstants.Epoch.AddMinutes(1), row.Since);   // the PR's open time, not its newest activity
        Assert.Equal(["open-review", "approve", "comment", "hand-to-agent"], row.Actions);
        Assert.False(first.Value.Idle);
        Assert.True(again.Value.Idle);

        _reviews.Waiting = [];   // the owner submitted a review: the PR left the Waiting on you group
        _ = await Tick();

        Assert.Equal([EventTypes.HomeRowRaised, EventTypes.HomeRowCleared], [.. (await Events()).Select(static e => e.Envelope.Type)]);
        Assert.Null((await _view.Get(HomeReviewRows.IdOf("jthorare/agentic-workflow", 3120), Token)).Value);
    }

    [Fact]
    public async Task New_commits_after_owner_review_changes_the_why_chip()
    {
        _reviews.Waiting = [Pull(ReviewWaitingKind.NewCommits, "reviewed, 1 new commit", opened: 1, activity: 5)];
        _ = await Tick();

        _reviews.Waiting = [Pull(ReviewWaitingKind.NewCommits, "reviewed, 2 new commits", opened: 1, activity: 9)];
        _ = await Tick();

        var events = await Events();
        Assert.Equal([EventTypes.HomeRowRaised, EventTypes.HomeRowChanged], [.. events.Select(static e => e.Envelope.Type)]);
        var raised = _h.Events.Payload<HomeRowRaised>(events[0]).Value.Row;
        Assert.Equal(HomeKind.ReviewNewCommits, raised.Kind);
        Assert.Equal(KnownInstants.Epoch.AddMinutes(5), raised.Since);   // new commits: the newest activity
        var held = (await _view.Get(HomeReviewRows.IdOf("jthorare/agentic-workflow", 3120), Token)).Value!;
        Assert.Equal("reviewed, 2 new commits", held.Facts.Single(static f => f.Kind == HomeFactKind.Why).Text);
    }

    [Fact]
    public async Task Without_a_github_connection_it_raises_nothing_keeps_rows_and_says_reviews_unavailable()
    {
        _reviews.Waiting = [Pull(ReviewWaitingKind.Requested, "review requested", opened: 1, activity: 5)];
        _ = await Tick();

        _reviews.Connect = new ReviewConnect("SND-REVIEW-008", "connect", "Connect GitHub", Connection: null);
        _reviews.Waiting = [];
        var pass = await Tick();

        Assert.True(pass.Value.Idle);
        Assert.Contains("reviews-unavailable", pass.Value.Summary, StringComparison.Ordinal);
        _ = Assert.Single(await Events());
        Assert.NotNull((await _view.Get(HomeReviewRows.IdOf("jthorare/agentic-workflow", 3120), Token)).Value);
    }

    private static ReviewRow Pull(ReviewWaitingKind kind, string text, int opened, int activity) =>
        new("jthorare/agentic-workflow", 3120, "fix: the home rank", "ana", Draft: false, KnownInstants.Epoch.AddMinutes(opened), KnownInstants.Epoch.AddMinutes(activity),
            kind, text, NewCommits: null, ReviewCi.Pass, RequiredOpen: null, ReviewRequiredState.NotRead, RequiredText: null, ClaimsDoc: false, "/reviews/jthorare/agentic-workflow/3120");

    private async Task<LeaseGrant> Grant() => _grant ??= await _h.HoldLease();

    // One pass a minute after the last, then the projector's fold of what it wrote (the real view folds the same events).
    private async Task<Result<ScheduledResult>> Tick()
    {
        var grant = await Grant();
        _h.Clock.Advance(TimeSpan.FromMinutes(1));
        var result = await _service.Run(new ScheduledRun(grant, _h.Clock.GetUtcNow()), Token);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        foreach (var recorded in await Events(after: _projected))
        {
            Fold(recorded);
            _projected = recorded.Sequence;
        }

        return result;
    }

    private void Fold(LedgerEvent recorded)
    {
        switch (recorded.Envelope.Type)
        {
            case EventTypes.HomeRowRaised:
                _view.Put(_h.Events.Payload<HomeRowRaised>(recorded).Value.Row);
                break;
            case EventTypes.HomeRowChanged:
                var change = _h.Events.Payload<HomeRowChanged>(recorded).Value;
                var current = _view.Get(change.Id, Token).AsTask().Result.Value!;   // why: the row was raised and folded before it changed
                _view.Put(current with { Version = change.Version, Title = change.Title ?? current.Title, Facts = change.Facts ?? current.Facts });
                break;
            case EventTypes.HomeRowCleared:
                _view.Remove(_h.Events.Payload<HomeRowCleared>(recorded).Value.Id);
                break;
            default:
                break;
        }
    }

    private async Task<IReadOnlyList<LedgerEvent>> Events(long after = 0) =>
        [.. (await _h.Store.ReadAfter(after, 1000, Token)).Value.Where(static e => e.Envelope.Type.StartsWith("home.", StringComparison.Ordinal))];

    // The Reviews list as the collector reads it: the Waiting on you group holds Waiting, or the connect state replaces the list.
    private sealed class FakeReviews : IService<ListReviewsRequest, ListReviewsResponse>
    {
        internal IReadOnlyList<ReviewRow> Waiting { get; set; } = [];

        internal ReviewConnect? Connect { get; set; }

        public ValueTask<Result<ListReviewsResponse>> Handle(ListReviewsRequest request, CancellationToken cancellationToken)
        {
            IReadOnlyList<ReviewListGroup> groups = Connect is null
                ? [new ReviewListGroup(ReviewGroupKind.Waiting, "Waiting on you", Waiting.Count == 0 ? [] : [new ReviewSection(ReviewSectionBy.Repo, Key: null, "jthorare/agentic-workflow", Waiting)])]
                : [];
            var response = new ListReviewsResponse(
                new AsOf(Cursor: 0, LedgerHead: 0, ProjectedAt: null, Rebuilding: false, Stalled: false), Connect is null ? "jthorare" : null, LoginPrompt: null, Notice: null, Freshness: [], Stale: null,
                new ReviewLibrary("ok", Docs: 0, WithErrors: 0, UnreadableRoots: 0, Text: string.Empty), Waiting.Count, groups, Empty: null, Connect);
            return ValueTask.FromResult(Results.Success(response));
        }
    }
}
