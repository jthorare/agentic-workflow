using Aw.CodeIndex.Infrastructure.Store;
using Aw.CodeIndex.Testing;

namespace Aw.CodeIndex.Tests.Store;

/// <summary>A build copies the live file. It checks it first, unless this process published it and nothing wrote it since (#6417).</summary>
public sealed partial class SqliteIndexStoreFilesTests
{
    [Fact]
    public async Task A_build_on_a_file_this_process_published_does_not_check_it_again()
    {
        var store = Store();
        await Publish(store);

        Assert.Equal(0, await ChecksOfABuild(store));
    }

    [Fact]
    public async Task A_build_after_a_restart_checks_the_live_file()
    {
        await Publish(Store());

        Assert.Equal(1, await ChecksOfABuild(Store()));
    }

    [Fact]
    public async Task A_build_checks_a_published_file_that_was_written_since()
    {
        var store = Store();
        await Publish(store);
        File.SetLastWriteTimeUtc(LiveFile, File.GetLastWriteTimeUtc(LiveFile).AddSeconds(1));

        Assert.Equal(1, await ChecksOfABuild(store));
    }

    [Fact]
    public async Task A_build_after_one_that_published_nothing_checks_the_live_file()
    {
        var store = Store();
        await Publish(store);
        _ = await ChecksOfABuild(store);

        Assert.Equal(1, await ChecksOfABuild(store));
    }

    // Begins an incremental build and drops it, and counts the checks of the live file.
    private static async Task<int> ChecksOfABuild(SqliteIndexStore store)
    {
        var checks = 0;
        store.Checking = () => checks++;
        await using var build = (await store.BeginBuild(_repo, incremental: true, _none)).Value;
        return checks;
    }
}
