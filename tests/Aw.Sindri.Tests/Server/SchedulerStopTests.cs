using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Host.Server;

namespace Aw.Sindri.Tests.Server;

/// <summary>What a stop of the scheduler does to a run it meets (issue 5651): a run that ended before the stop keeps its row, and a run the stop made fail gets none.</summary>
public sealed class SchedulerStopTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task A_failure_is_recorded_when_the_stop_comes_just_before_its_row_is_written()
    {
        await using var rig = await SchedulerRig.Start([new ScriptedService(ScriptedService.Worked, ScriptedService.Failed, ScriptedService.Quiet)], ("tidy", "5s"));
        await rig.Begin();
        await rig.Step(4);   // the first run was at once; the next slot, the failing one, is one second away
        var stopping = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.H.Store.BeforeAppend = _ =>
        {
            rig.H.Store.BeforeAppend = null;
            stopping.SetResult(rig.Stop());   // the service has failed and its row isn't written yet
        };

        rig.H.Clock.Advance(TimeSpan.FromSeconds(1));
        await stopping.Task.Unwrap().WaitAsync(Token);
        await rig.Restart();
        await rig.Step(6);

        Assert.Equal([ServiceOutcome.Ok, ServiceOutcome.Failed, ServiceOutcome.Ok], rig.Runs("tidy").Select(r => r.Outcome));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_that_fails_because_of_the_stop_is_not_recorded()
    {
        var service = new FailsWhenStopped();
        await using var rig = await SchedulerRig.Start([service], ("tidy", "5s"));
        await rig.Begin();
        await service.Started.WaitAsync(Token);

        await rig.Stop();

        Assert.Empty(rig.Runs("tidy"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stop_waits_a_fixed_time_for_a_write_that_hangs_then_logs_the_lost_row()
    {
        await using var rig = await SchedulerRig.Start([new ScriptedService(ScriptedService.Worked, ScriptedService.Failed)], ("tidy", "5s"));
        await rig.Begin();
        await rig.Step(4);
        var hung = new TaskCompletionSource();
        rig.H.Store.HoldAppend = hung.Task;
        await rig.Step(1);   // the failing run's row hangs, and the loop goes on
        var armed = rig.Clock.Arms;

        var stop = rig.Stop();
        await AssertEndsAfterTheWait(rig, stop, armed);

        Assert.Equal([ServiceOutcome.Ok], rig.Runs("tidy").Select(r => r.Outcome));
        hung.SetResult();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_write_that_blocks_its_thread_after_the_stop_does_not_hold_the_stop()
    {
        var service = new WorksAfterTheStop();
        await using var rig = await SchedulerRig.Start([service], ("tidy", "5s"));
        using var unlocked = new ManualResetEventSlim();
        rig.H.Store.BeforeAppend = _ => unlocked.Wait(Token);   // as SQLite does while another process holds the ledger
        await rig.Begin();
        await service.Started.WaitAsync(Token);
        await rig.Clock.ArmedBeyond(0);
        var armed = rig.Clock.Arms;

        var stop = rig.Stop();
        await AssertEndsAfterTheWait(rig, stop, armed);

        unlocked.Set();
    }

    private static async Task AssertEndsAfterTheWait(SchedulerRig rig, Task stop, int armed)
    {
        await rig.Clock.ArmedBeyond(armed);
        rig.H.Clock.Advance(SchedulerHost.StopWait - TimeSpan.FromMilliseconds(1));
        Assert.False(stop.IsCompleted);
        rig.H.Clock.Advance(TimeSpan.FromMilliseconds(1));
        await stop.WaitAsync(TimeSpan.FromSeconds(30), RealTime.Clock, Token);
        Assert.Contains(rig.Log.Lines, static l => l.Contains("'tidy' ran but its service.ran is lost", StringComparison.Ordinal));
    }

    /// <summary>A service that does its work and ends well, but only once the stop came.</summary>
    private sealed class WorksAfterTheStop : IScheduledService
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Started => _started.Task;

        public ServiceName Identity() => ServiceName.From("tidy");

        public async ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
        {
            var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var registration = cancellationToken.Register(stopped.SetResult);
            _started.SetResult();
            await stopped.Task;
            return ScriptedService.Worked.Value;
        }
    }

    /// <summary>A service that runs until the stop, and answers with an error instead of a cancellation.</summary>
    private sealed class FailsWhenStopped : IScheduledService
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Started => _started.Task;

        public ServiceName Identity() => ServiceName.From("tidy");

        public async ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
        {
            var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var registration = cancellationToken.Register(stopped.SetResult);
            _started.SetResult();
            await stopped.Task;
            return SindriErrors.ServiceFailed.With("git exited 143");
        }
    }
}
