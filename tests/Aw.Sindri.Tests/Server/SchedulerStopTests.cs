using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Scheduling;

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
