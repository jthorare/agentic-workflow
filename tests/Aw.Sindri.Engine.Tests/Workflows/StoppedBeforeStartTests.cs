using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Temporalio.Activities;
using Temporalio.Exceptions;
using Temporalio.Testing;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>What a stop of the worker does to a step that reads what its block needs (issue 7119): the block has not started, so the step is left for the next start.</summary>
[Lane(TestLane.Unit)]
public sealed class StoppedBeforeStartTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_stop_while_a_step_prepares_leaves_it_for_the_next_start(bool readFails)
    {
        var ended = await Assert.ThrowsAsync<ApplicationFailureException>(() => Prepare(ActivityCancelReason.WorkerShutdown, readFails));

        Assert.Contains("Sindri stopped before this could start", ended.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_cancel_of_the_run_while_a_step_prepares_stays_a_cancel() =>
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Prepare(ActivityCancelReason.CancelRequested, readFails: true));

    [Fact]
    public async Task A_read_that_fails_without_a_stop_is_the_steps_own_failure() =>
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => new ActivityEnvironment().RunAsync(() => StoppedBeforeStart.Before<int>(ActivityExecutionContext.Current, static () => throw new InvalidOperationException("broken"))));

    // the worker cancels in the middle of the read, which then fails or still answers
    private static Task<int> Prepare(ActivityCancelReason reason, bool readFails)
    {
        var environment = new ActivityEnvironment();
        return environment.RunAsync(() => StoppedBeforeStart.Before(ActivityExecutionContext.Current, () =>
        {
            environment.Cancel(reason);
            return readFails ? Task.FromCanceled<int>(environment.CancellationTokenSource.Token) : Task.FromResult(1);
        }));
    }
}
