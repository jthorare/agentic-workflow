using Aw.Kernel.Testing;
using RunProcesses = Aw.BugFix.Infrastructure.Processes;

namespace Aw.BugFix.Tests.Processes;

/// <summary>
/// The output of a finished program is kept on a busy computer. Its readers once ran on the thread pool: with every pool thread taken they
/// read nothing in the 5 s after the exit, and the judge's answer was gone ("judge printed no JSON envelope").
/// </summary>
[Lane(TestLane.Integration)]
[Collection(BusyPool.Name)]
public sealed class ProcessOutputTests
{
    [Fact]
    public void The_output_is_read_while_every_pool_thread_is_busy()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "runs /bin/sh");
        // Never disposed: pool items queued behind the held ones still wait on it after the test ends.
#pragma warning disable CA2000
        var release = new ManualResetEventSlim();
#pragma warning restore CA2000
        HoldThePool(release, TestContext.Current.CancellationToken);
        try
        {
            var ran = RunProcesses.Capture(RunProcesses.Start("/bin/sh", ["-c", "cat; echo problem >&2"]), TimeSpan.FromSeconds(60), "answer");

            Assert.Equal((0, "answer", "problem\n"), (ran.ExitCode, ran.Output, ran.Error));
        }
        finally
        {
            release.Set();
        }
    }

    // Queues more blocking items than the pool has threads, and lets them start.
    private static void HoldThePool(ManualResetEventSlim release, CancellationToken cancellationToken)
    {
        ThreadPool.GetMinThreads(out var workers, out _);
        // the pool adds a thread or two each second while its queue doesn't move, so the queue is longer than it can work off in the 5 s
        for (var i = 0; i < workers + 200; i++)
        {
            _ = ThreadPool.UnsafeQueueUserWorkItem(_ => WaitSilently(release, cancellationToken), state: null);
        }

        RealTime.Sleep(TimeSpan.FromMilliseconds(200));
    }

    private static void WaitSilently(ManualResetEventSlim release, CancellationToken cancellationToken)
    {
        try
        {
            release.Wait(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // test cancelled while pool threads were held
        }
    }
}
