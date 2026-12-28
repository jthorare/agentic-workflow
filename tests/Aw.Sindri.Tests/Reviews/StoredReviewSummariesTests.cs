using Aw.Kernel.Testing;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.ListReviews;
using Aw.Sindri.Infrastructure.Reviews;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;
using static Aw.Sindri.Tests.Reviews.ReviewPulls;

namespace Aw.Sindri.Tests.Reviews;

/// <summary>The CI the Reviews list shows from the stored summaries, and what it leaves for the background read (#5996).</summary>
[Lane(TestLane.Integration)]
public sealed class StoredReviewSummariesTests : IDisposable
{
    private const string Link = "https://github.com/acme/api/pull/1";
    private readonly TempHome _home = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly FileReviewSummaries _cache;
    private readonly ReviewHeadReads _behind;
    private readonly StoredReviewSummaries _stored;

    public StoredReviewSummariesTests()
    {
        _cache = new FileReviewSummaries(new FakeSindriHome(_home.Path));
        _behind = new ReviewHeadReads(_clock);
        _stored = new StoredReviewSummaries(_cache, _behind);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    private static ReviewSummary Summary(string sha, ReviewCi ci) => new(sha, ci, RequiredOpen: 0, KnownInstants.Epoch, Known: RequiredChecksKnown.Decided);

    private async Task Store(ReviewSummary summary) => _ = (await _cache.Write(new ReviewPullRef("acme", "api", 1), summary, Token)).Value;

    // An ask waits in the queue or there is none: a read that is not done at once has nothing to take.
    private async Task<bool> HasAsk()
    {
        using var stop = new CancellationTokenSource();
        var next = _behind.Next(stop.Token).AsTask();
        var has = next.IsCompletedSuccessfully;
        await stop.CancelAsync();
        return has;
    }

    [Theory]
    [InlineData(ReviewCi.Fail)]
    [InlineData(ReviewCi.Cancelled)]
    public async Task A_red_or_cancelled_head_is_asked_about_every_few_minutes_because_a_check_can_run_again_on_it(ReviewCi ci)
    {
        var stored = Summary(Head, ci);
        await Store(stored);

        Assert.Equal(stored, (await _stored.Read([Pull(number: 1, url: Link)], review: null, Token))[("acme/api", 1)]);
        Assert.True(await HasAsk());
        _behind.Answered([Pull(number: 1, url: Link)]);

        _clock.Advance(ReviewHeadReads.RerunEvery - TimeSpan.FromSeconds(1));
        _ = await _stored.Read([Pull(number: 1, url: Link)], review: null, Token);
        Assert.False(await HasAsk());

        _clock.Advance(TimeSpan.FromSeconds(1));
        _ = await _stored.Read([Pull(number: 1, url: Link)], review: null, Token);
        Assert.True(await HasAsk());
    }

    [Fact]
    public async Task A_finished_summary_is_shown_and_nothing_is_asked()
    {
        var stored = Summary(Head, ReviewCi.Pass);
        await Store(stored);

        var read = await _stored.Read([Pull(url: Link)], review: null, Token);

        Assert.Equal(stored, read[("acme/api", 1)]);
        Assert.False(await HasAsk());
    }

    [Fact]
    public async Task A_running_summary_is_shown_while_it_is_read_again_behind_the_list()
    {
        var running = Summary(Head, ReviewCi.Running);
        await Store(running);

        var read = await _stored.Read([Pull(url: Link)], review: null, Token);

        Assert.Equal(running, read[("acme/api", 1)]);
        Assert.Equal(1, Assert.Single((await _behind.Next(Token)).Pulls).Number);
    }

    [Fact]
    public async Task A_new_head_shows_nothing_of_the_older_head_and_asks_for_its_own()   // the older commit's green under the new commit's row is a wrong answer
    {
        await Store(Summary(Old, ReviewCi.Pass));

        var read = await _stored.Read([Pull(url: Link)], review: null, Token);

        Assert.Empty(read);
        Assert.Equal(Head, Assert.Single((await _behind.Next(Token)).Pulls).HeadSha);
    }

    [Fact]
    public async Task A_PR_with_no_head_or_link_is_not_asked_for()
    {
        var read = await _stored.Read([Pull(number: 1, head: null, url: Link), Pull(number: 2, url: null)], review: null, Token);

        Assert.Empty(read);
        Assert.False(await HasAsk());
    }

    [Fact]
    public async Task A_list_read_after_every_event_asks_once_per_30_seconds()
    {
        _ = await _stored.Read([Pull(url: Link)], review: null, Token);
        _ = await _behind.Next(Token);

        _clock.Advance(ReviewHeadReads.Every - TimeSpan.FromSeconds(1));
        _ = await _stored.Read([Pull(url: Link)], review: null, Token);
        Assert.False(await HasAsk());

        _clock.Advance(TimeSpan.FromSeconds(1));
        _ = await _stored.Read([Pull(url: Link)], review: null, Token);
        Assert.True(await HasAsk());
    }

    [Fact]
    public async Task An_ask_made_too_early_is_taken_when_the_30_seconds_are_over_without_another_list()   // a push right after a read: on a quiet box no later list asks again
    {
        _ = await _stored.Read([Pull(url: Link)], review: null, Token);
        _ = await _behind.Next(Token);
        _ = await _stored.Read([Pull(number: 2, url: Link)], review: null, Token);

        var next = _behind.Next(Token).AsTask();
        Assert.False(next.IsCompleted);
        _clock.Advance(ReviewHeadReads.Every);

        Assert.Equal(2, Assert.Single((await next.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token)).Pulls).Number);
    }
}
