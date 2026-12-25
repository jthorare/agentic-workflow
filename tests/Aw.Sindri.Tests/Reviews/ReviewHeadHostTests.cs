using System.Collections.Concurrent;
using System.Threading.Channels;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.ListReviews;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Tests.Launching;
using Aw.Sindri.Tests.Server;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Reviews;

/// <summary>The loop that reads the Reviews list's CI from the forge (#5996): it stores what it finds, and goes on after a pass that throws.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewHeadHostTests
{
    private readonly SliceHarness _h = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private IEnumerable<string> Signals => _h.Store.Events.Where(static e => e.Envelope.Type == EventTypes.ReviewCiChanged).Select(static e => e.IdempotencyKey);

    [Fact]
    public async Task It_stores_the_CI_of_the_next_ask_after_a_pass_that_threw()
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var forge = new FakePullRequests(["github.com"]);
        var pull = forge.Add(new PullRepo("github.com", "acme", "api"), "feat/x", ReviewPulls.Head);
        pull.Checks = new PullChecks(PullChecksState.Passing, ReviewPulls.Head, [], Passed: 1, Pending: 0, [new PullCheckRun("ui-tests", "github-actions", "success", ReviewPulls.Head)]);
        var summaries = new FirstReadThrows();
        var asked = new ReviewHeadReads(clock);
        var log = new ListLogger<ReviewHeadHost>();
        using var host = new ReviewHeadHost(asked, new ReviewSummaryReader(summaries, forge, clock, new ListLogger<ReviewSummaryReader>()), new ReviewCiSignal(_h.Held, _h.Store, _h.Events, clock), log);
        await host.StartAsync(Token);

        asked.Ask([ReviewPulls.Pull(url: pull.Link)], review: null);
        await summaries.Threw.WaitAsync(Token);
        clock.Advance(ReviewHeadReads.Every);
        asked.Ask([ReviewPulls.Pull(url: pull.Link)], review: null);
        var written = await summaries.Written.ReadAsync(Token);
        await host.StopAsync(Token);

        Assert.Equal((ReviewPulls.Head, ReviewCi.Pass), (written.Sha, written.Ci));
        _ = Assert.Single(log.Lines);
    }

    [Fact]
    public async Task The_app_is_told_when_the_stored_CI_changed_and_the_next_list_shows_it()
    {
        _ = await _h.HoldLease();
        var forge = new FakePullRequests(["github.com"]);
        var pull = forge.Add(new PullRepo("github.com", "acme", "api"), "feat/x", ReviewPulls.Head);
        pull.Checks = Checks(PullChecksState.Pending, conclusion: string.Empty);
        var summaries = new KeptSummaries();
        var asked = new ReviewHeadReads(_h.Clock);
        var list = new StoredReviewSummaries(summaries, asked);
        using var host = new ReviewHeadHost(asked, new ReviewSummaryReader(summaries, forge, _h.Clock, new ListLogger<ReviewSummaryReader>()), new ReviewCiSignal(_h.Held, _h.Store, _h.Events, _h.Clock), new ListLogger<ReviewHeadHost>());
        await host.StartAsync(Token);

        Assert.Empty(await List());
        await LauncherRig.Until(() => Signals.Take(2).Count() == 1);
        Assert.Equal(ReviewCi.Running, (await List()).Values.Single().Ci);

        await Pass();
        _ = Assert.Single(Signals);   // CI still runs: nothing changed, so nobody is told

        pull.Checks = Checks(PullChecksState.Passing, "success");
        await Pass();
        await LauncherRig.Until(() => Signals.Take(3).Count() == 2);
        Assert.Equal(ReviewCi.Pass, (await List()).Values.Single().Ci);
        await host.StopAsync(Token);
        Assert.Equal(2, Signals.Count());

        async Task<IReadOnlyDictionary<(string Repo, int Number), ReviewSummary>> List() => await list.Read([ReviewPulls.Pull(url: pull.Link)], review: null, Token);

        async Task Pass()
        {
            var written = summaries.Writes;
            _h.Clock.Advance(ReviewHeadReads.Every);
            _ = await List();
            await LauncherRig.Until(() => summaries.Writes > written);
        }
    }

    [Fact]
    public async Task Without_a_lease_nothing_is_told()
    {
        await new ReviewCiSignal(_h.Held, _h.Store, _h.Events, _h.Clock).Changed(1, Token);

        Assert.Empty(Signals);
    }

    [Fact]
    public async Task A_refused_repo_is_one_change_when_refused_and_one_when_it_answers()
    {
        var forge = new FakePullRequests(["github.com"]);
        forge.GetFailuresByRepo["acme/locked"] = SindriErrors.ForgeRepoRefused.With("AW-FORGE-009: Resource not accessible");
        var locked = ReviewPulls.Pull(repo: "acme/locked", number: 1, url: "https://github.com/acme/locked/pull/1");
        var asked = new ReviewHeadReads(_h.Clock);
        var reader = new ReviewSummaryReader(new KeptSummaries(), forge, _h.Clock, new ListLogger<ReviewSummaryReader>());

        Assert.Equal(1, await Changes());
        Assert.True(asked.IsRefused("acme/locked"));
        Assert.Equal(0, await Changes());

        _ = forge.GetFailuresByRepo.Remove("acme/locked");
        forge.Add(new PullRepo("github.com", "acme", "locked"), "feat/x", ReviewPulls.Head).Checks = Checks(PullChecksState.Passing, "success");

        Assert.Equal(1, await Changes());   // the stored summary and the repo answering again are one change
        Assert.False(asked.IsRefused("acme/locked"));

        async Task<int> Changes()
        {
            var changes = 0;
            _ = await reader.Read([locked], review: null, () => Interlocked.Increment(ref changes), asked, Token);
            return changes;
        }
    }

    [Fact]
    public void The_signal_reaches_the_app_and_names_no_PR()
    {
        var entry = Assert.Single(EventCatalog.All, static e => e.Type == "review.ci.changed");

        Assert.Equal((true, typeof(ReviewCiChanged)), (entry.Public, entry.PublicPayload));
        Assert.Equal(["Pulls", "At"], typeof(ReviewCiChanged).GetProperties().Select(static p => p.Name), StringComparer.Ordinal);
    }

    private static PullChecks Checks(PullChecksState state, string conclusion) =>
        new(state, ReviewPulls.Head, [], Passed: conclusion.Length > 0 ? 1 : 0, Pending: conclusion.Length > 0 ? 0 : 1, [new PullCheckRun("ui-tests", "github-actions", conclusion, ReviewPulls.Head)]);

    private sealed class KeptSummaries : IReviewSummaries
    {
        private readonly ConcurrentDictionary<string, ReviewSummary> _kept = new(StringComparer.Ordinal);
        private int _writes;

        public int Writes => Volatile.Read(ref _writes);

        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(_kept.GetValueOrDefault(sha)));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(_kept.Values.MaxBy(static s => s.At)));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken)
        {
            _kept[summary.Sha] = summary;
            _ = Interlocked.Increment(ref _writes);
            return ValueTask.FromResult(Results.Success(Unit.Value));
        }
    }

    private sealed class FirstReadThrows : IReviewSummaries
    {
        private readonly TaskCompletionSource _threw = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Channel<ReviewSummary> _written = Channel.CreateUnbounded<ReviewSummary>();

        public Task Threw => _threw.Task;

        public ChannelReader<ReviewSummary> Written => _written.Reader;

        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) =>
            _threw.TrySetResult() ? throw new InvalidOperationException("disk") : ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken)
        {
            _ = _written.Writer.TryWrite(summary);
            return ValueTask.FromResult(Results.Success(Unit.Value));
        }
    }
}
