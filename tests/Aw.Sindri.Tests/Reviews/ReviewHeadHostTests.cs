using System.Threading.Channels;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.ListReviews;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Tests.Server;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Reviews;

/// <summary>The loop that reads the Reviews list's CI from the forge (#5996): it stores what it finds, and goes on after a pass that throws.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewHeadHostTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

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
        using var host = new ReviewHeadHost(asked, new ReviewSummaryReader(summaries, forge, clock, new ListLogger<ReviewSummaryReader>()), log);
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
