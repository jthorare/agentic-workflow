using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The two callers of Auto-move's settle step (issue 5567): the run's finish, which a failed step never fails, and the pass at serve start and every minute.</summary>
public sealed class GraphRunBoardOutcomeTests
{
    private static readonly WorkflowRunId _run = WorkflowRunId.From("nightly@1:1");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task The_finish_settles_the_run_and_survives_an_error_a_throw_and_a_host_without_boards()
    {
        var outcomes = new Outcomes();
        var step = new GraphRunBoardOutcome(outcomes, NullLogger<GraphRunBoardOutcome>.Instance);

        await step.AfterSuccess(_run, Token);
        outcomes.Fail = SindriErrors.ViewsBehind.With("views haven't caught up");
        await step.AfterSuccess(_run, Token);   // does not throw
        outcomes.Throw = new InvalidOperationException("boom");
        await step.AfterSuccess(_run, Token);
        await new GraphRunBoardOutcome(outcomes: null, NullLogger<GraphRunBoardOutcome>.Instance).AfterSuccess(_run, Token);

        Assert.Equal([_run, _run, _run], outcomes.Settled);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_pass_runs_at_start_and_again_each_minute_also_after_a_failed_one()
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var store = new InMemorySindriStore(clock, new FakeProcessProbe());
        var held = new HeldLease();
        held.Hold((await store.Acquire(new FakeProcessProbe().Self(), Token)).Value);
        var outcomes = new Outcomes { Fail = SindriErrors.ViewsBehind.With("views haven't caught up") };
        using var host = new BoardRunOutcomesHost(outcomes, held, clock, NullLogger<BoardRunOutcomesHost>.Instance);

        await host.StartAsync(Token);
        await outcomes.Passed(1, Token);
        for (var spin = 0; outcomes.Passes < 2 && spin < 500; spin++)
        {
            clock.Advance(TimeSpan.FromMinutes(1));
            await Task.Delay(10, Token);
        }

        await host.StopAsync(Token);
        Assert.True(outcomes.Passes >= 2, "the pass after a failed one never ran");
    }

    private sealed class Outcomes : IBoardRunOutcomes
    {
        private readonly TaskCompletionSource _first = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _passes;

        internal List<WorkflowRunId> Settled { get; } = [];

        internal int Passes => Volatile.Read(ref _passes);

        internal Error? Fail { get; set; }

        internal Exception? Throw { get; set; }

        internal Task Passed(int count, CancellationToken cancellationToken) => Passes >= count ? Task.CompletedTask : _first.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        public ValueTask<Result<bool>> Settle(WorkflowRunId run, CancellationToken cancellationToken)
        {
            Settled.Add(run);
            return Throw is { } thrown ? throw thrown : ValueTask.FromResult<Result<bool>>(Fail is { } failed ? failed : true);
        }

        public ValueTask<Result<int>> SettleEnded(CancellationToken cancellationToken)
        {
            _ = Interlocked.Increment(ref _passes);
            _ = _first.TrySetResult();
            return ValueTask.FromResult<Result<int>>(Fail is { } failed ? failed : 0);
        }
    }
}
