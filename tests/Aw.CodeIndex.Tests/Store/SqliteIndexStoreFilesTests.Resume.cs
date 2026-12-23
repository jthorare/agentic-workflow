using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Values;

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
}
