using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Worktrees;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// The background folder sizes (issue 5042): a read answers at once from memory and never measures; a measure runs only in <c language="text">MeasureNext</c>, once per queued folder;
/// an old size is served while the folder is measured again; a folder that is gone has no size.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class WorktreeSizeCacheTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly Dictionary<string, long?> _disk = new(StringComparer.Ordinal) { ["/w/a"] = 100 };
    private int _walks;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private WorktreeSizeCache Cache() => new(_clock, (path, _) =>
    {
        _walks++;
        return _disk.GetValueOrDefault(path);
    });

    [Fact]
    public async Task A_read_measures_nothing_and_answers_null_until_a_measure_ended()
    {
        var cache = Cache();

        var before = cache.Read("/w/a");
        var walksAfterRead = _walks;
        await cache.MeasureNext(Token);

        Assert.Null(before);
        Assert.Equal(0, walksAfterRead);
        Assert.Equal(100L, cache.Read("/w/a"));
        Assert.Equal(1, _walks);
    }

    [Fact]
    public async Task A_folder_read_many_times_is_queued_once()
    {
        var cache = Cache();
        _ = cache.Read("/w/a");
        _ = cache.Read("/w/a");
        _ = cache.Read("/w/a");
        await cache.MeasureNext(Token);
        _ = cache.Read("/w/a");   // fresh: not queued again

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var next = cache.MeasureNext(stop.Token).AsTask();
        var waiting = !next.IsCompleted;
        await stop.CancelAsync();

        Assert.True(waiting);
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => next);
        Assert.Equal(1, _walks);
    }

    [Fact]
    public async Task An_old_size_is_served_while_the_folder_is_measured_again()
    {
        var cache = Cache();
        _ = cache.Read("/w/a");
        await cache.MeasureNext(Token);
        _disk["/w/a"] = 250;
        _clock.Advance(WorktreeSizeCache.Fresh);

        var old = cache.Read("/w/a");
        await cache.MeasureNext(Token);

        Assert.Equal(100L, old);
        Assert.Equal(250L, cache.Read("/w/a"));
    }

    [Fact]
    public async Task A_folder_the_measure_could_not_read_has_no_size()
    {
        var cache = Cache();
        _ = cache.Read("/w/gone");

        await cache.MeasureNext(Token);

        Assert.Null(cache.Read("/w/gone"));
    }

    [Fact]
    public async Task A_measure_that_throws_leaves_the_folder_without_a_size_and_lets_it_queue_again()
    {
        var fail = true;
        var cache = new WorktreeSizeCache(_clock, (_, _) => fail ? throw new InvalidOperationException("disk") : 7);
        _ = cache.Read("/w/a");

        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => cache.MeasureNext(Token).AsTask());
        var afterFailure = cache.Read("/w/a");
        fail = false;
        await cache.MeasureNext(Token);

        Assert.Null(afterFailure);
        Assert.Equal(7L, cache.Read("/w/a"));
    }
}
