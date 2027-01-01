using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Scheduling;
using Aw.Sindri.Testing;
using Temporalio.Activities;
using Temporalio.Exceptions;
using Temporalio.Testing;
using Temporalio.Worker.Interceptors;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>What waits while the writes are paused (issue 7057): a run's records and its next step, each inside its own attempt.</summary>
[Lane(TestLane.Unit)]
public sealed class PauseInterceptorTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);
    private readonly HeldLease _held = new();
    private readonly LeaseGrant _old = new(FakeProcessProbe.Holder(100), 3, KnownInstants.Epoch.AddMinutes(1));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("GraphRunBlock", true)]
    [InlineData("GraphRunBlock", false)]
    [InlineData("GraphRecordNode", true)]
    [InlineData("GraphFinish", false)]
    [InlineData("CloseAgentNode", false)]
    public async Task A_record_and_a_step_wait_until_the_writes_are_open(string type, bool local)
    {
        Pause();
        var body = new Body();

        var running = Run(type, body, local: local);
        await Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System, Token);
        var runsInPause = body.Runs;
        Resume();
        _ = await running.WaitAsync(_patience, TimeProvider.System, Token);

        Assert.Equal(0, runsInPause);
        Assert.Equal(1, body.Runs);
    }

    [Fact]
    public async Task Watching_an_agent_goes_on_in_a_pause()
    {
        Pause();
        var body = new Body();

        _ = await Run("WatchAgentNode", body).WaitAsync(_patience, TimeProvider.System, Token);

        Assert.Equal(1, body.Runs);
    }

    [Fact]
    public async Task A_record_that_the_pause_met_halfway_runs_again_after_it()
    {
        _held.Hold(_old);
        var body = new Body { First = Refused };

        var running = Run("GraphRecordNode", body);
        await Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System, Token);
        Resume();
        _ = await running.WaitAsync(_patience, TimeProvider.System, Token);

        Assert.Equal(2, body.Runs);
    }

    [Fact]
    public async Task A_step_that_the_pause_met_halfway_never_runs_twice()
    {
        _held.Hold(_old);
        var body = new Body { First = Refused };

        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => Run("GraphRunBlock", body).WaitAsync(_patience, TimeProvider.System, Token));

        Assert.Equal(1, body.Runs);
    }

    [Fact]
    public async Task A_pause_that_outlasts_the_wait_says_so_in_plain_words()
    {
        Pause();
        var body = new Body();

        var failed = await Assert.ThrowsAsync<ApplicationFailureException>(() => Run("GraphRunBlock", body, attempt: TimeSpan.FromMilliseconds(200)).WaitAsync(_patience, TimeProvider.System, Token));

        Assert.StartsWith(SindriErrors.LeasePaused.Code, failed.Message, StringComparison.Ordinal);
        Assert.Contains("so busy that Sindri could save nothing", failed.Message, StringComparison.Ordinal);
        Assert.Equal(0, body.Runs);
    }

    [Theory]
    [InlineData("GraphRecordNode", true)]
    [InlineData("GraphRecordNode", false)]
    [InlineData("GraphRunBlock", false)]
    public async Task A_stop_of_the_worker_ends_the_wait(string type, bool local)
    {
        Pause();
        var body = new Body();
        var stop = new CancellationTokenSource();

        var running = Run(type, body, local: local, stop: stop);
        await stop.CancelAsync();

        var ended = await Assert.ThrowsAsync<ApplicationFailureException>(() => running.WaitAsync(_patience, TimeProvider.System, Token));
        Assert.Contains("Sindri stopped", ended.Message, StringComparison.Ordinal);
        Assert.Equal(0, body.Runs);
    }

    [Theory]
    [InlineData("GraphRecordNode")]
    [InlineData("GraphRunBlock")]
    public async Task A_cancel_by_the_stopping_worker_ends_the_wait_as_a_stop_does(string type)
    {
        Pause();
        var body = new Body();
        var cancel = new CancellationTokenSource();

        var running = Run(type, body, cancel: cancel);   // the worker cancels first and tells of its stop a moment later
        await cancel.CancelAsync();

        var ended = await Assert.ThrowsAsync<ApplicationFailureException>(() => running.WaitAsync(_patience, TimeProvider.System, Token));
        Assert.Contains("Sindri stopped", ended.Message, StringComparison.Ordinal);
        Assert.Equal(0, body.Runs);
    }

    [Fact]
    public async Task A_cancel_of_the_run_stays_a_cancel()
    {
        Pause();
        var cancel = new CancellationTokenSource();

        var running = Run("GraphRunBlock", new Body(), cancel: cancel, reason: ActivityCancelReason.CancelRequested);
        await cancel.CancelAsync();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(_patience, TimeProvider.System, Token));
    }

    [Fact]
    public async Task A_record_that_the_stopping_worker_cancels_halfway_is_asked_for_again()
    {
        _held.Hold(_old);
        var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        var body = new Body { First = cancel.Token.ThrowIfCancellationRequested };

        var ended = await Assert.ThrowsAsync<ApplicationFailureException>(() => Run("GraphRecordNode", body, cancel: cancel).WaitAsync(_patience, TimeProvider.System, Token));

        Assert.Contains("Sindri stopped", ended.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_attempt_waits_for_half_an_hour()
    {
        Assert.Equal(TimeSpan.FromMinutes(30), GraphActivityOptions.Write.StartToCloseTimeout * PauseInterceptor.Share);
        Assert.Equal(TimeSpan.FromMinutes(30), GraphActivityOptions.Detached.StartToCloseTimeout * PauseInterceptor.Share);
        Assert.Equal(TimeSpan.FromMinutes(30), GraphActivityOptions.Block.StartToCloseTimeout * PauseInterceptor.Share);
    }

    private void Refused()
    {
        _ = _held.PauseWrites(_old, KnownInstants.Epoch);
        throw new InvalidOperationException("SND-LEASE-004: refused");
    }

    private void Pause()
    {
        _held.Hold(_old);
        Assert.True(_held.PauseWrites(_old, KnownInstants.Epoch));
    }

    private void Resume() => Assert.True(_held.ResumeWrites(_old with { Epoch = 4 }, KnownInstants.Epoch.AddMinutes(5)));

    private Task<object?> Run(string type, Body body, bool local = false, TimeSpan? attempt = null, CancellationTokenSource? stop = null, CancellationTokenSource? cancel = null, ActivityCancelReason reason = ActivityCancelReason.WorkerShutdown)
    {
        var environment = new ActivityEnvironment();
        environment = new ActivityEnvironment { Info = environment.Info with { ActivityType = type, IsLocal = local, StartToCloseTimeout = attempt ?? TimeSpan.FromHours(1) }, WorkerShutdownTokenSource = stop ?? new CancellationTokenSource(), CancellationTokenSource = cancel ?? new CancellationTokenSource(), CancelReason = reason };
        var interceptor = new PauseInterceptor(_held).InterceptActivity(body);
        var definition = ActivityDefinition.Create(type, typeof(void), [], 0, static _ => null);
        return environment.RunAsync(() => interceptor.ExecuteActivityAsync(new ExecuteActivityInput(definition, [], Headers: null)));
    }

    // why: null, because the body is the end of the chain and calls no next interceptor
    private sealed class Body() : ActivityInboundInterceptor(null!)
    {
        private int _runs;

        public int Runs => Volatile.Read(ref _runs);

        public Action? First { get; init; }

        public override Task<object?> ExecuteActivityAsync(ExecuteActivityInput input)
        {
            if (Interlocked.Increment(ref _runs) == 1)
            {
                First?.Invoke();
            }

            return Task.FromResult<object?>(null);
        }
    }
}
