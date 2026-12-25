using Aw.CodeIndex.Infrastructure.Store;
using Microsoft.Extensions.Time.Testing;

namespace Aw.CodeIndex.Tests.Store;

public sealed partial class SqliteIndexStoreFilesTests
{
    [Fact]
    public async Task A_file_that_becomes_live_between_the_sweeps_pointer_read_and_its_lock_stays_gh6149()
    {
        var store = Store();
        await Publish(store);
        var older = Leave($"fixture.{OldUlid}.db", old: true);
        var sweeper = Store();
        sweeper.LiveRead = ulid =>
        {
            if (string.Equals(ulid, OldUlid, StringComparison.Ordinal))
            {
                sweeper.LiveRead = null;
                File.WriteAllText(Pointer, OldUlid + "\n");
            }
        };

        Assert.True((await sweeper.Sweep(_repo, _none)).IsSuccess);

        Assert.True(File.Exists(older));
    }

    [Theory]
    [InlineData(-60, 0)]
    [InlineData(0, 20)]
    public async Task A_build_keeps_its_file_while_it_copies_gh6149(int builderClockMinutes, int sweeperClockMinutes)
    {
        await Publish(Store());
        var builder = new SqliteIndexStore(Indexes, new FakeTimeProvider(_now.AddMinutes(builderClockMinutes)), new InProcessRepoIndexLock());
        var sweeper = new SqliteIndexStore(Indexes, new FakeTimeProvider(_now.AddMinutes(sweeperClockMinutes)), new InProcessRepoIndexLock());
        builder.BuildFileCreated = async () => Assert.True((await sweeper.Sweep(_repo, _none)).IsSuccess);

        await using var build = (await builder.BeginBuild(_repo, incremental: true, _none)).Value;

        Assert.True((await build.Publish(build.Previous!.Meta, _none)).IsSuccess);
        Assert.True(File.Exists(LiveFile));
    }

    // An older Sindri takes no lease: .building is all that says its file is being made.
    [Fact]
    public async Task The_file_of_a_build_that_takes_no_lease_stays_gh6149()
    {
        var store = Store();
        await Publish(store);
        var older = Leave($"fixture.{OldUlid}.db", old: true);
        await File.WriteAllTextAsync(Path.Combine(Indexes, "fixture.building"), OldUlid + "\n", _none);

        Assert.True((await store.Sweep(_repo, _none)).IsSuccess);

        Assert.True(File.Exists(older));
        Assert.False(File.Exists(older + ".lock"));
    }

    // A dead build holds no lease, so only .interrupted keeps what may be hours of work (issue 5680).
    [Fact]
    public async Task The_file_of_an_interrupted_build_that_nobody_holds_stays_gh6149()
    {
        var store = Store();
        await Publish(store);
        var interrupted = Leave($"fixture.{OldUlid}.db", old: true);
        await File.WriteAllTextAsync(Path.Combine(Indexes, "fixture.interrupted"), OldUlid + "\n", _none);

        Assert.True((await store.Sweep(_repo, _none)).IsSuccess);

        Assert.True(File.Exists(interrupted));
    }

    [Fact]
    public async Task Sweep_deletes_nothing_when_the_pointer_cannot_be_read_gh6149()
    {
        var store = Store();
        await Publish(store);
        var older = Leave($"fixture.{OldUlid}.db", old: true);
        await File.WriteAllTextAsync(Pointer, "not a ulid", _none);

        Assert.True((await store.Sweep(_repo, _none)).IsSuccess);

        Assert.True(File.Exists(older));
    }

    [Fact]
    public async Task A_folder_that_cannot_be_written_is_read_and_swept_without_a_failure_gh6149()
    {
        if (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess)
        {
            Assert.Skip("needs a folder the test can't write");
            return;
        }

        var store = Store();
        await Publish(store);
        var older = Leave($"fixture.{OldUlid}.db", old: true);
        File.Delete(LiveFile + ".lock");
        File.SetUnixFileMode(Indexes, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var opened = await store.OpenRead(_repo, _none);
            Assert.True(opened.IsSuccess);
            await opened.Value.DisposeAsync();
            Assert.True((await store.Sweep(_repo, _none)).IsSuccess);
            Assert.True(File.Exists(older));
        }
        finally
        {
            File.SetUnixFileMode(Indexes, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
