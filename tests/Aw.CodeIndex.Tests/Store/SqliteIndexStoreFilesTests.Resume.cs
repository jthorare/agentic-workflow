using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Values;
using Aw.CodeIndex.Infrastructure.Store;

namespace Aw.CodeIndex.Tests.Store;

public sealed partial class SqliteIndexStoreFilesTests
{
    private const string Stamp = "parser-1:aaaa";

    private string InterruptedRecord => Path.Combine(Indexes, "fixture.interrupted");

    [Fact]
    public async Task A_build_whose_process_died_is_resumed_and_the_sweep_leaves_it_alone_gh5680()
    {
        var died = (await Store().ResumeOrBegin(_repo, Stamp, _none)).Value;
        Assert.True((await died.WriteFiles([FileOf("src/A.cs", Symbol("src/A.cs", "A.Run"))], _none)).IsSuccess);
        var file = Assert.Single(Directory.GetFiles(Indexes, "fixture.*.db"));
        File.SetLastWriteTimeUtc(file, _now.UtcDateTime.AddHours(-3));

        var restarted = Store();   // its own lock, as in a new process; the first build is never disposed before it
        Assert.True((await restarted.Sweep(_repo, _none)).IsSuccess);
        var next = (await restarted.ResumeOrBegin(_repo, Stamp, _none)).Value;

        Assert.True(next.Resumed);
        Assert.Equal("src/A.cs", Assert.Single((await next.StoredFiles(_none)).Value).Path);
        Assert.False(File.Exists(Pointer));
        await next.DisposeAsync();
        await died.DisposeAsync();
    }

    [Fact]
    public async Task A_kept_file_outlives_an_embed_runs_build_and_goes_when_it_is_dropped_gh5680()
    {
        var store = Store();
        await Publish(store);
        var live = LiveFile;
        var stopped = (await store.ResumeOrBegin(_repo, Stamp, _none)).Value;
        stopped.Keep();
        await stopped.DisposeAsync();
        var kept = Assert.Single(Directory.GetFiles(Indexes, "fixture.*.db"), f => !string.Equals(f, live, StringComparison.Ordinal));

        await (await store.BeginBuild(_repo, incremental: true, _none)).Value.DisposeAsync();
        Assert.True(File.Exists(kept));

        await (await store.ResumeOrBegin(_repo, "parser-2:aaaa", _none)).Value.DisposeAsync();
        Assert.Equal([live], Directory.GetFiles(Indexes, "fixture.*.db"));
        Assert.False(File.Exists(InterruptedRecord));
    }

    [Fact]
    public async Task A_record_left_by_a_death_just_after_the_publish_never_opens_or_deletes_the_live_index_gh5680()
    {
        var store = Store();
        await Publish(store);
        File.Copy(Pointer, InterruptedRecord);

        var build = (await store.ResumeOrBegin(_repo, Stamp, _none)).Value;
        await using (build)
        {
            Assert.False(build.Resumed);
            Assert.True(build.Incremental);
        }

        Assert.True(File.Exists(LiveFile));
        Assert.NotNull((await store.ReadHeader(_repo, _none)).Value);
    }

    [Fact]
    public async Task A_published_index_holds_no_mark_of_the_build_and_no_record_is_left_gh5680()
    {
        var build = (await Store().ResumeOrBegin(_repo, Stamp, _none)).Value;
        await using (build)
        {
            Assert.True(File.Exists(InterruptedRecord));
            Assert.True((await build.Publish(new IndexMeta(CommitSha.From(new string('a', 40)), "main", _now, CodeIndexRules.SchemaVersion, "parser-1", LockSha: null, new IndexCounts(0, 0, 0)), _none)).IsSuccess);
        }

        Assert.Equal(0L, await Scalar(LiveFile, "SELECT COUNT(*) FROM meta WHERE key LIKE 'resume%'"));
        Assert.False(File.Exists(InterruptedRecord));
    }

    [Fact]
    public async Task A_damaged_interrupted_build_is_dropped_gh5680()
    {
        var store = Store();
        var stopped = (await store.ResumeOrBegin(_repo, Stamp, _none)).Value;
        stopped.Keep();
        await stopped.DisposeAsync();
        await File.WriteAllBytesAsync(Assert.Single(Directory.GetFiles(Indexes, "fixture.*.db")), [.. Enumerable.Repeat((byte)'x', 8192)], _none);

        var build = (await store.ResumeOrBegin(_repo, Stamp, _none)).Value;
        await using (build)
        {
            Assert.False(build.Resumed);
            _ = Assert.Single(Directory.GetFiles(Indexes, "fixture.*.db"));
        }
    }

    [Fact]
    public async Task A_build_stopped_as_it_publishes_is_resumed_gh5680()
    {
        var store = Store();
        var build = (await store.ResumeOrBegin(_repo, Stamp, _none)).Value;
        Assert.True((await build.WriteFiles([FileOf("src/A.cs", Symbol("src/A.cs", "A.Run"))], _none)).IsSuccess);
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await build.Publish(
            new IndexMeta(CommitSha.From(new string('a', 40)), "main", _now, CodeIndexRules.SchemaVersion, "parser-1", LockSha: null, new IndexCounts(0, 0, 0)), new CancellationToken(canceled: true)));
        build.Keep();
        await build.DisposeAsync();

        var next = (await store.ResumeOrBegin(_repo, Stamp, _none)).Value;
        await using (next)
        {
            Assert.True(next.Resumed);
            _ = Assert.Single((await next.StoredFiles(_none)).Value);
        }

        Assert.False(File.Exists(Pointer));
    }

    [Fact]
    public async Task A_kept_file_that_can_not_be_opened_now_fails_the_build_and_stays_gh5680()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var store = Store();
        var kept = await Kept(store, _repo);
        File.SetUnixFileMode(kept, UnixFileMode.None);
        var refused = await store.ResumeOrBegin(_repo, Stamp, _none);
        File.SetUnixFileMode(kept, UnixFileMode.UserRead | UnixFileMode.UserWrite);

        Assert.Equal("AW-DATA-002", refused.Error.Code);
        var next = (await store.ResumeOrBegin(_repo, Stamp, _none)).Value;
        await using (next)
        {
            Assert.True(next.Resumed);
        }
    }

    // The other repo may have left the profile, so no build of its own comes to drop the file.
    [Theory]
    [InlineData(6, true)]
    [InlineData(8, false)]
    public async Task A_sweep_of_any_repo_drops_a_kept_file_after_seven_days_gh5680(int days, bool stays)
    {
        var store = Store();
        var kept = await Kept(store, RepoName.From("gone.repo"));
        File.SetLastWriteTimeUtc(kept, _now.UtcDateTime.AddDays(-days));

        Assert.True((await store.Sweep(_repo, _none)).IsSuccess);

        Assert.Equal(stays, File.Exists(kept));
        Assert.Equal(stays, File.Exists(Path.Combine(Indexes, "gone.repo.interrupted")));
    }

    [Fact]
    public async Task A_kept_file_older_than_seven_days_is_dropped_not_resumed_gh5680()
    {
        var store = Store();
        var kept = await Kept(store, _repo);
        File.SetLastWriteTimeUtc(kept, _now.UtcDateTime.AddDays(-8));

        var build = (await store.ResumeOrBegin(_repo, Stamp, _none)).Value;
        await using (build)
        {
            Assert.False(build.Resumed);
            Assert.False(File.Exists(kept));
        }
    }

    private async Task<string> Kept(SqliteIndexStore store, RepoName repo)
    {
        var stopped = (await store.ResumeOrBegin(repo, Stamp, _none)).Value;
        stopped.Keep();
        await stopped.DisposeAsync();
        return Assert.Single(Directory.GetFiles(Indexes, $"{repo.Value}.*.db"));
    }
}
