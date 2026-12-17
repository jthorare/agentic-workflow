using Aw.Kernel.Testing;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Server;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The loop that measures the worktree folders (issue 5042): one folder at a time, on after a folder that throws, and over when the host stops, also in the middle of a walk.</summary>
[Lane(TestLane.Unit)]
public sealed class WorktreeSizeHostTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task It_measures_one_folder_at_a_time_and_goes_on_after_one_that_throws()
    {
        var (running, most) = (0, 0);
        var last = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cache = new WorktreeSizeCache(TimeProvider.System, (path, stop) =>
        {
            most = Math.Max(most, Interlocked.Increment(ref running));
            try
            {
                return path switch
                {
                    "/w/broken" => throw new InvalidOperationException("disk"),
                    _ => 5,
                };
            }
            finally
            {
                _ = Interlocked.Decrement(ref running);
                if (string.Equals(path, "/w/last", StringComparison.Ordinal))
                {
                    last.SetResult();
                }
            }
        });
        foreach (var path in (string[])["/w/a", "/w/broken", "/w/b", "/w/last"])
        {
            _ = cache.Read(path);
        }

        var log = new ListLogger<WorktreeSizeHost>();
        using var host = new WorktreeSizeHost(cache, log);
        await host.StartAsync(Token);
        await last.Task.WaitAsync(Token);
        await host.StopAsync(Token);

        Assert.Equal(1, most);
        Assert.Equal(5L, cache.Read("/w/b"));
        Assert.Null(cache.Read("/w/broken"));
        _ = Assert.Single(log.Lines);
    }

    [Fact]
    public async Task It_stops_with_the_host_in_the_middle_of_a_walk()
    {
        var walking = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var never = new ManualResetEventSlim();
        var cache = new WorktreeSizeCache(TimeProvider.System, (_, stop) =>
        {
            walking.SetResult();
            never.Wait(stop);   // a tree of many GB: it ends only when the host cancels it
            return 1;
        });
        _ = cache.Read("/w/big");
        using var host = new WorktreeSizeHost(cache, new ListLogger<WorktreeSizeHost>());
        await host.StartAsync(Token);
        await walking.Task.WaitAsync(Token);

        await host.StopAsync(Token);

        Assert.True(host.ExecuteTask!.IsCompletedSuccessfully);   // why: StartAsync set it
        Assert.Null(cache.Read("/w/big"));
    }
}
