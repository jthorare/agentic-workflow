using Aw.Forge.Core;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features;
using Aw.Sindri.Features.GetReviewPage;
using Aw.Sindri.Features.ListReviews;
using Aw.Sindri.Features.SendReviewFix;
using Aw.Sindri.Infrastructure.Reviews;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Reviews;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Forge;

/// <summary>
/// How often Sindri reads a pull request's whole thread list (issue 5604): once for the review page, which shows the threads, and never for a list row or a fix task, which don't.
/// One read of a pull request with 890 threads takes over 30 s. These run over the real port adapter, so a read hidden inside another port call counts too.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class ThreadReadCountTests : IDisposable
{
    private const string Login = "joi-example";
    private readonly SliceHarness _h = new();
    private readonly TempHome _home = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    private async Task Approve()
    {
        var profile = ProfileRules.Check(new SindriProfile(1, "thor", Review: new PrReviewSettings(Login))).Value;
        _ = await _h.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
    }

    private async Task<ReviewPageModel> Page(OnePullForge world)
    {
        await Approve();
        var home = new FakeSindriHome(_home.Path);
        var service = new GetReviewPageService(
            _h.Profiles, new FakeReviewPageStore().Syncing("acme/api"), new ReviewPageReader(world.Pulls), new ReviewPageFactsReader(world.Pulls, new FakeReviewEvidence(), new Status(), _h.Clock),
            new ReviewPageCache(new FileReviewPages(home, _h.Clock), new FileReviewSummaries(home), new Status(), _h.Clock), new FakeGitHubAccount());
        return (await service.Handle(new GetReviewPageRequest("acme", "api", 1), Token)).Value;
    }

    [Fact]
    public async Task A_page_load_reads_the_threads_once()
    {
        using var world = await OnePullForge.Open(Token);
        world.Comment();

        var page = await Page(world);

        Assert.Equal(2, Assert.IsType<ConversationData>(Conversation(page).Data).Threads.Count);
        Assert.Equal(1, world.Forge.ThreadReads);
    }

    [Fact]
    public async Task A_page_load_reads_them_once_more_when_the_head_moves()
    {
        using var world = await OnePullForge.Open(Token);
        world.Forge.BeforeThreads = world.MoveHead;

        var page = await Page(world);

        Assert.Equal(OnePullForge.NextHead, page.Pr.Head.Sha);
        Assert.Equal(2, world.Forge.ThreadReads);
    }

    [Fact]
    public async Task A_thread_read_that_fails_is_the_panels_error_and_the_page_still_loads()
    {
        using var world = await OnePullForge.Open(Token);
        world.Forge.ThreadsFailure = ForgeErrors.Rejected.With("more than 3000 comments");

        var page = await Page(world);

        Assert.Equal((OnePullForge.Head, null), (page.Pr.Head.Sha, page.Offline));
        Assert.Equal(("error", "Couldn't read threads: AW-FORGE-007: more than 3000 comments"), (Conversation(page).State, Conversation(page).Text));
    }

    [Fact]
    public async Task A_failed_thread_read_shows_the_threads_of_the_last_good_read_and_says_when_that_was()
    {
        using var world = await OnePullForge.Open(Token);
        world.Comment();
        var readAt = _h.Clock.GetUtcNow();
        _ = await Page(world);
        world.Forge.ThreadsFailure = ForgeErrors.Unavailable.With("the thread read timed out");
        _h.Clock.Advance(TimeSpan.FromMinutes(14));
        _ = await Page(world);
        _h.Clock.Advance(TimeSpan.FromMinutes(14));

        var failed = await Page(world);

        Assert.Null(failed.Offline);
        Assert.Equal(("error", "Couldn't read threads: AW-FORGE-005: the thread read timed out"), (Conversation(failed).State, Conversation(failed).Text));   // not ready: the strip would show a tick
        Assert.Equal(2, ThreadsOf(failed));
        var note = Assert.Single(failed.Strip, static s => string.Equals(s.Panel, "conversation", StringComparison.Ordinal));
        Assert.Equal(("threads from 00:00, couldn't read them again", readAt), (note.Text, note.At));
        Assert.Equal(3, world.Forge.ThreadReads);   // every load tries again
    }

    [Fact]
    public async Task A_good_thread_read_after_a_failed_one_replaces_the_earlier_threads()
    {
        using var world = await OnePullForge.Open(Token);
        world.Comment();
        _ = await Page(world);
        world.Forge.ThreadsFailure = ForgeErrors.Unavailable.With("the thread read timed out");
        _ = await Page(world);
        world.Forge.ThreadsFailure = null;
        world.Comment();

        var good = await Page(world);

        Assert.Equal(4, ThreadsOf(good));
        Assert.DoesNotContain(good.Strip, static s => string.Equals(s.Panel, "conversation", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_page_whose_thread_read_failed_does_not_replace_the_cached_page_of_that_head()
    {
        using var world = await OnePullForge.Open(Token);
        world.Comment();
        _ = await Page(world);
        world.Forge.ThreadsFailure = ForgeErrors.Unavailable.With("the thread read timed out");
        _h.Clock.Advance(TimeSpan.FromMinutes(14));
        _ = await Page(world);
        world.Forge.PullFailure = ForgeErrors.Unavailable.With("github can't be reached");

        var offline = await Page(world);

        Assert.Equal("as of 00:00, the PR may have moved", offline.Offline?.Text);
        Assert.Equal(2, ThreadsOf(offline));
    }

    [Fact]
    public async Task A_page_whose_thread_read_failed_is_cached_until_a_better_one_of_that_head_is_read()
    {
        using var world = await OnePullForge.Open(Token);
        world.Comment();
        world.Forge.ThreadsFailure = ForgeErrors.Unavailable.With("the thread read timed out");
        _ = await Page(world);
        world.Forge.PullFailure = ForgeErrors.Unavailable.With("github can't be reached");
        var first = await Page(world);
        (world.Forge.ThreadsFailure, world.Forge.PullFailure) = (null, null);
        _ = await Page(world);
        world.Forge.PullFailure = ForgeErrors.Unavailable.With("github can't be reached");

        var second = await Page(world);

        Assert.Equal(("error", OnePullForge.Head), (Conversation(first).State, first.Pr.Head.Sha));
        Assert.Equal(2, ThreadsOf(second));
    }

    [Fact]
    public async Task A_list_row_never_reads_the_threads()
    {
        using var world = await OnePullForge.Open(Token);
        var reader = new ReviewSummaryReader(new FileReviewSummaries(new FakeSindriHome(_home.Path)), world.Pulls, _h.Clock, NullLogger<ReviewSummaryReader>.Instance);

        var rows = await reader.Read([ReviewPulls.Pull(url: OnePullForge.Link)], review: null, Token);

        Assert.Equal(ReviewCi.Pass, rows[("acme/api", 1)].Ci);
        Assert.Equal(0, world.Forge.ThreadReads);
    }

    [Fact]
    public async Task Finding_the_target_of_a_fix_never_reads_the_threads()
    {
        using var world = await OnePullForge.Open(Token);
        await Approve();
        var facts = new FakeReviewFacts().With(new ReviewFactsSnapshot([ReviewPulls.Pull(author: Login, url: OnePullForge.Link)], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, [])));
        var targets = new FixTargets(new ReviewPullLinks(_h.Profiles, new Synced(), facts), world.Pulls, NullLogger<FixTargets>.Instance);

        var target = await targets.Resolve(new SendReviewFixRequest("acme", "api", 1, "line", "Guard the null.", OnePullForge.Head, Source: null, "src/a.cs", 42, Side: null, Item: null), Token);

        Assert.True(target.IsSuccess);
        Assert.Equal(0, world.Forge.ThreadReads);
    }

    private static int ThreadsOf(ReviewPageModel page) => Assert.IsType<ConversationData>(Conversation(page).Data).Threads.Count;

    private static ReviewPagePanel Conversation(ReviewPageModel page) => Assert.Single(page.Panels, static p => string.Equals(p.Key, "conversation", StringComparison.Ordinal));

    private sealed class Synced : IReviewRepos
    {
        private static readonly string[] _synced = ["acme/api"];

        ValueTask<Result<IReadOnlyList<string>>> IReviewRepos.Synced(CancellationToken cancellationToken) => ValueTask.FromResult<Result<IReadOnlyList<string>>>(_synced);
    }

    private sealed class Status : IProjectorStatus
    {
        public ViewsStatus Current { get; } = new(1, 1, ProjectedAt: null, Rebuilding: false, Stalled: false, StalledAt: null, StalledType: null);

        public ValueTask<Result<Unit>> WaitFor(long sequence, TimeSpan limit, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
