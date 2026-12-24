using Aw.CodeIndex.Infrastructure.Store;
using Microsoft.Extensions.Time.Testing;

namespace Aw.CodeIndex.Tests.Store;

public sealed partial class SqliteIndexStoreFilesTests
{
    [Fact]
    public async Task A_publish_between_the_sweeps_pointer_read_and_its_lock_keeps_the_new_live_file_gh6149()
    {
        var store = Store();
        await Publish(store);
        var earlier = new SqliteIndexStore(Indexes, new FakeTimeProvider(_now.AddHours(-1)), new InProcessRepoIndexLock());
        var sweeper = Store();
        sweeper.LiveRead = () =>
        {
            sweeper.LiveRead = null;
            Publish(earlier).GetAwaiter().GetResult();
        };

        Assert.True((await sweeper.Sweep(_repo, _none)).IsSuccess);

        Assert.True(File.Exists(LiveFile));
    }

    [Fact]
    public async Task A_build_keeps_its_file_while_it_copies_after_the_clock_stepped_back_gh6149()
    {
        var store = Store();
        await Publish(store);
        await using (var pad = new FileStream(LiveFile, FileMode.Append))
        {
            var block = new byte[1024 * 1024];
            for (var i = 0; i < 600; i++)
            {
                await pad.WriteAsync(block, _none);
            }
        }

        var back = new SqliteIndexStore(Indexes, new FakeTimeProvider(_now.AddHours(-1)), new InProcessRepoIndexLock());
        var sweeper = Store();
        using var stop = new CancellationTokenSource();
        var sweeping = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                _ = await sweeper.Sweep(_repo, _none);
                await Task.Delay(20, _none);
            }
        }, _none);
        try
        {
            await using var build = (await back.BeginBuild(_repo, incremental: true, _none)).Value;
            Assert.True((await build.Publish(build.Previous!.Meta, _none)).IsSuccess);
        }
        finally
        {
            await stop.CancelAsync();
            await sweeping;
        }
    }
}
