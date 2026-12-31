using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Intents;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Intents;

/// <summary>Tests for <see cref="PhoneIntentRunner"/> covering warm leases, read fallback, write no-fallback, single-flight dials, deadlines, cancellation, and disposal.</summary>
[Trait("Lane", "unit")]
public sealed class PhoneIntentRunnerTests
{
    [Fact]
    public void PhoneIntentRunner_leases_warm_LinkSession_so_StopAll_cannot_sever_inflight_call() => UiPump.Run(async () =>
    {
        var (_, ports, book) = await SetupPairedAsync();
        var session = new LinkSession(ports);
        session.Pick(PhoneRig.Studio);
        await session.Connect();
        Assert.Equal(LinkPhase.Connected, session.StateOf(PhoneRig.Studio.Id).Phase);

        var telemetry = new RecordingIntentTelemetry();
        using var runner = new PhoneIntentRunner(ports, book, () => session, telemetry);
        var outcome = await RunHeldAndStopAllAsync(runner, session, TestContext.Current.CancellationToken);

        Assert.True(outcome.IsSuccess);
        Assert.Equal(LinkPhase.Idle, session.StateOf(PhoneRig.Studio.Id).Phase);
        Assert.Equal(0, session.ActiveLeaseCount(PhoneRig.Studio.Id));
        var recorded = Assert.Single(telemetry.Events);
        Assert.Equal("leased", recorded.Phase);
        Assert.Equal("ok", recorded.Outcome);
    });

    [Fact]
    public void PhoneIntentRunner_falls_back_once_to_oneshot_for_idempotent_read_when_leased_transport_drops() => UiPump.Run(async () =>
    {
        var (_, ports, book) = await SetupPairedAsync();
        var session = new LinkSession(ports);
        session.Pick(PhoneRig.Studio);
        await session.Connect();

        var telemetry = new RecordingIntentTelemetry();
        using var runner = new PhoneIntentRunner(ports, book, () => session, telemetry);
        var attempts = 0;

        var result = await runner.ExecuteAsync(
            "CheckReviews",
            PhoneRig.Studio.Id.Value,
            isIdempotentRead: true,
            (ctx, _) =>
            {
                attempts++;
                if (attempts == 1)
                {
                    Assert.True(ctx.UsedLease);
                    return Task.FromResult<Result<string>>(new Error("SND-UI-002", ErrorKind.Unavailable, "tunnel closed"));
                }

                Assert.False(ctx.UsedLease);
                return Task.FromResult<Result<string>>("ok-from-oneshot");
            },
            TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal("ok-from-oneshot", result.Value);
        Assert.Equal(2, attempts);
        Assert.Contains(telemetry.Events, static e => e.Phase == "leased" && e.Outcome == "fallback");
        Assert.Contains(telemetry.Events, static e => e.Phase == "oneshot" && e.Outcome == "ok");
    });

    [Fact]
    public void PhoneIntentRunner_does_not_fallback_to_oneshot_for_non_idempotent_write_on_transient_failure() => UiPump.Run(async () =>
    {
        var (_, ports, book) = await SetupPairedAsync();
        var session = new LinkSession(ports);
        session.Pick(PhoneRig.Studio);
        await session.Connect();

        var telemetry = new RecordingIntentTelemetry();
        using var runner = new PhoneIntentRunner(ports, book, () => session, telemetry);
        var attempts = 0;

        var result = await runner.ExecuteAsync(
            "TellMate",
            PhoneRig.Studio.Id.Value,
            isIdempotentRead: false,
            (ctx, _) =>
            {
                attempts++;
                Assert.True(ctx.UsedLease);
                return Task.FromResult<Result<string>>(new Error("SND-UI-002", ErrorKind.Unavailable, "tunnel dropped mid-write"));
            },
            TestContext.Current.CancellationToken);

        Assert.True(result.IsError);
        Assert.Equal("SND-UI-002", result.Error.Code);
        Assert.Equal(1, attempts);
        var recorded = Assert.Single(telemetry.Events);
        Assert.Equal("leased", recorded.Phase);
        Assert.Equal("error", recorded.Outcome);
    });

    [Fact]
    public async Task PhoneIntentRunner_serializes_concurrent_oneshot_dials_per_computer_within_15s_deadline()
    {
        var (rig, ports, book) = await SetupPairedAsync();
        var telemetry = new RecordingIntentTelemetry();
        using var runner = new PhoneIntentRunner(ports, book, sessionProvider: null, telemetry);
        var ct = TestContext.Current.CancellationToken;

        await AssertSingleFlightSerializationAsync(runner, telemetry, ct);
        await AssertFifteenSecondDeadlineAsync(runner, rig, telemetry, ct);
    }

    [Fact]
    public async Task PhoneIntentRunner_reports_caller_cancellation_distinctly_from_timeout()
    {
        var (rig, ports, book) = await SetupPairedAsync();
        var telemetry = new RecordingIntentTelemetry();
        using var runner = new PhoneIntentRunner(ports, book, sessionProvider: null, telemetry);
        using var callerCts = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var running = runner.ExecuteAsync<int>(
            "CheckNeedsYou",
            PhoneRig.Studio.Id.Value,
            isIdempotentRead: true,
            async (ctx, token) =>
            {
                Assert.False(ctx.UsedLease);
                _ = started.TrySetResult();
                await Task.Delay(TimeSpan.FromSeconds(60), rig.Clock, token);
                return 0;
            },
            callerCts.Token);

        await started.Task;
        await callerCts.CancelAsync();
        var cancelled = await running;

        Assert.True(cancelled.IsError);
        Assert.Equal("AW-INTENT-008", cancelled.Error.Code);
        var recorded = Assert.Single(telemetry.Events);
        Assert.Equal("oneshot", recorded.Phase);
        Assert.Equal("cancelled", recorded.Outcome);
    }

    [Fact]
    public async Task PhoneIntentRunner_dispose_waits_for_inflight_oneshot_and_rejects_new_calls()
    {
        var (_, ports, book) = await SetupPairedAsync();
        var runner = new PhoneIntentRunner(ports, book);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var inflight = runner.ExecuteAsync<int>(
            "CheckNeedsYou",
            PhoneRig.Studio.Id.Value,
            isIdempotentRead: true,
            async (_, _) =>
            {
                _ = entered.TrySetResult();
                await release.Task;
                return 7;
            },
            TestContext.Current.CancellationToken);

        await entered.Task;
        runner.Dispose();
        var rejected = await runner.ExecuteAsync("CheckNeedsYou", PhoneRig.Studio.Id.Value, isIdempotentRead: true, static (_, _) => Task.FromResult<Result<int>>(1), TestContext.Current.CancellationToken);
        _ = release.TrySetResult();
        var completed = await inflight;

        Assert.True(rejected.IsError);
        Assert.Equal("AW-INTENT-019", rejected.Error.Code);
        Assert.True(completed.IsSuccess);
        Assert.Equal(7, completed.Value);
    }

    private static async Task<(PhoneRig Rig, PhonePorts Ports, PhoneBook Book)> SetupPairedAsync()
    {
        var saved = new SavedComputer(PhoneRig.Studio, HasKey: true, LastConnected: KnownInstants.Epoch);
        var rig = new PhoneRig(saved) { KeepTrying = false };
        await rig.Paired(PhoneRig.Studio);
        return (rig, rig.Ports(), new PhoneBook(rig.Store));
    }

    private static async Task<Result<int>> RunHeldAndStopAllAsync(PhoneIntentRunner runner, LinkSession session, CancellationToken ct)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var intentTask = runner.ExecuteAsync(
            "CheckNeedsYou",
            PhoneRig.Studio.Id.Value,
            isIdempotentRead: true,
            async (ctx, token) =>
            {
                Assert.True(ctx.UsedLease);
                _ = entered.TrySetResult();
                await release.Task.WaitAsync(token);
                Assert.Equal(LinkPhase.Connected, session.StateOf(PhoneRig.Studio.Id).Phase);
                var list = await ctx.Api.NeedsYou(ctx.Address, token);
                return list.IsError ? (Result<int>)list.Error : list.Value.Rows.Count;
            },
            ct);

        await entered.Task;
        var stopAllTask = session.StopAll();
        await Task.Yield();
        Assert.False(stopAllTask.IsCompleted);
        Assert.Equal(LinkPhase.Connected, session.StateOf(PhoneRig.Studio.Id).Phase);
        Assert.Null(session.TryAcquireIntentLease(PhoneRig.Studio.Id));

        _ = release.TrySetResult();
        var outcome = await intentTask;
        await stopAllTask;
        return outcome;
    }

    private static async Task AssertSingleFlightSerializationAsync(PhoneIntentRunner runner, RecordingIntentTelemetry telemetry, CancellationToken ct)
    {
        var active = 0;
        var peak = 0;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var call1 = runner.ExecuteAsync("CheckNeedsYou", PhoneRig.Studio.Id.Value, isIdempotentRead: true, async (ctx, token) =>
        {
            peak = Math.Max(peak, Interlocked.Increment(ref active));
            _ = entered.TrySetResult();
            try
            {
                await release.Task.WaitAsync(token);
                var list = await ctx.Api.NeedsYou(ctx.Address, token);
                return list.IsError ? (Result<int>)list.Error : list.Value.Rows.Count;
            }
            finally
            {
                _ = Interlocked.Decrement(ref active);
            }
        }, ct);

        await entered.Task;
        var call2 = runner.ExecuteAsync("CheckBoardStatus", PhoneRig.Studio.Id.Value, isIdempotentRead: true, (_, _) =>
        {
            peak = Math.Max(peak, Interlocked.Increment(ref active));
            _ = Interlocked.Decrement(ref active);
            return Task.FromResult<Result<int>>(42);
        }, ct);

        await Task.Yield();
        Assert.False(call2.IsCompleted);
        _ = release.TrySetResult();
        Assert.True((await call1).IsSuccess && (await call2).IsSuccess);
        Assert.Equal(1, peak);
        Assert.Equal(2, telemetry.Events.Count);
        Assert.All(telemetry.Events, static e => Assert.Equal("oneshot", e.Phase));
    }

    private static async Task AssertFifteenSecondDeadlineAsync(PhoneIntentRunner runner, PhoneRig rig, RecordingIntentTelemetry telemetry, CancellationToken ct)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hung = runner.ExecuteAsync<int>(
            "CheckNeedsYou",
            PhoneRig.Studio.Id.Value,
            isIdempotentRead: true,
            async (ctx, token) =>
            {
                Assert.False(ctx.UsedLease);
                _ = started.TrySetResult();
                await Task.Delay(TimeSpan.FromSeconds(60), rig.Clock, token);
                return 0;
            },
            ct);

        await started.Task;
        rig.Clock.Advance(TimeSpan.FromSeconds(16));
        var timedOut = await hung;

        Assert.True(timedOut.IsError);
        Assert.Equal("AW-INTENT-007", timedOut.Error.Code);
        Assert.Equal(ErrorKind.Timeout, timedOut.Error.Kind);
        Assert.Contains(telemetry.Events, static e => e.Phase == "oneshot" && e.Outcome == "timeout");
    }
}
