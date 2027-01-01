using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Values;
using Aw.CodeIndex.Infrastructure.Store;

namespace Aw.CodeIndex.Tests.Store;

/// <summary>An embed run publishes one index per batch: what a batch costs, and what it keeps (issue 6335).</summary>
public sealed partial class SqliteIndexStoreFilesTests
{
    private static readonly DateTime _longAgo = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    // The file system's own copy keeps the source's time and can share its blocks; reading and writing the file does neither.
    [Fact]
    public async Task A_build_copies_the_live_file_with_the_file_systems_own_copy()
    {
        var store = Store();
        await Publish(store);
        File.SetLastWriteTimeUtc(LiveFile, _longAgo);
        var copied = default(DateTime);
        store.BuildFileCopied = path => copied = File.GetLastWriteTimeUtc(path);

        await using var build = (await store.BeginBuild(_repo, incremental: true, _none)).Value;

        Assert.Equal(_longAgo, copied);
    }

    [Fact]
    public async Task The_build_file_is_private_and_new_whatever_the_live_file_is()
    {
        var store = Store();
        await Publish(store);
        File.SetLastWriteTimeUtc(LiveFile, _longAgo);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(LiveFile, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);
        }

        var copy = string.Empty;
        store.BuildFileCopied = path => copy = path;

        await using var build = (await store.BeginBuild(_repo, incremental: true, _none)).Value;

        Assert.NotEqual(_longAgo, File.GetLastWriteTimeUtc(copy));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(copy));
        }
    }

    [Fact]
    public async Task A_run_of_three_batches_checks_the_live_file_once()
    {
        await PublishThreeSymbols(Store());
        var store = Store();
        var checks = 0;
        store.Checking = () => checks++;

        for (var batch = 0; batch < 3; batch++)
        {
            await EmbedOne(store);
        }

        Assert.Equal(1, checks);
        Assert.Equal(new EmbeddingProgress(3, 3), await Counted(store));
    }

    [Fact]
    public async Task A_stop_after_the_second_batch_keeps_the_vectors_of_both()
    {
        var store = Store();
        await PublishThreeSymbols(store);
        await EmbedOne(store);
        await EmbedOne(store);

        await using (var stopped = (await store.BeginBuild(_repo, incremental: true, _none)).Value)
        {
            var candidate = Assert.Single((await stopped.EmbedCandidates(after: null, 1, _none)).Value);
            Assert.True((await stopped.WriteEmbeddings([Vector(candidate.Symbol)], _none)).IsSuccess);
        }

        Assert.Equal(new EmbeddingProgress(2, 3), await Counted(Store()));
    }

    [Fact]
    public async Task A_build_between_two_batches_loses_nothing_and_the_next_batch_goes_on_from_it()
    {
        var store = Store();
        await PublishThreeSymbols(store);
        await EmbedOne(store);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        await using (var build = (await store.BeginBuild(_repo, incremental: true, _none)).Value)
        {
            Assert.True((await build.WriteFiles([FileOf("src/B.cs", Pending("src/B.cs", "B.Run"))], _none)).IsSuccess);
            Assert.True((await build.Publish(build.Previous!.Meta, _none)).IsSuccess);
        }

        await EmbedOne(store);

        Assert.Equal(new EmbeddingProgress(2, 4), await Counted(store));
    }

    // A copy that shares the live file's blocks is not in the page cache: read in small pieces from disk, one batch took longer than before (issue 6335).
    [Fact]
    public async Task A_build_reads_its_copy_from_start_to_end_before_it_uses_it()
    {
        var store = Store();
        await PublishThreeSymbols(store);
        var read = 0L;
        store.BuildFileRead = bytes => read = bytes;
        var live = new FileInfo(LiveFile).Length;

        await using var build = (await store.BeginBuild(_repo, incremental: true, _none)).Value;

        Assert.Equal(live, read);
    }

    [Fact]
    public async Task A_torn_copy_does_not_become_the_index()
    {
        var store = Store();
        await PublishThreeSymbols(store);
        var pointer = await File.ReadAllTextAsync(Pointer, _none);
        store.BuildFileCopied = static path =>
        {
            using var copy = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            copy.SetLength(copy.Length / 2);
        };
        _time.Advance(TimeSpan.FromMilliseconds(1));

        var published = await TryPublishUnchanged(store);

        Assert.False(published);
        Assert.Equal(pointer, await File.ReadAllTextAsync(Pointer, _none));
        Assert.Equal(new EmbeddingProgress(0, 3), await Counted(Store()));
    }

    private static async Task<bool> TryPublishUnchanged(SqliteIndexStore store)
    {
        var begun = await store.BeginBuild(_repo, incremental: true, _none);
        if (begun.IsError)
        {
            return false;
        }

        await using var build = begun.Value;
        return (await build.Publish(build.Previous!.Meta, _none)).IsSuccess;
    }

    private static SymbolRecord Pending(string file, string qualified) => Symbol(file, qualified) with { Body = "return;" };

    private static EmbeddingRecord Vector(SymbolRef symbol) => new(symbol, "m", new float[] { 1, 0 });

    private async Task PublishThreeSymbols(SqliteIndexStore store)
    {
        _time.Advance(TimeSpan.FromMilliseconds(1));
        await using var build = (await store.BeginBuild(_repo, incremental: false, _none)).Value;
        Assert.True((await build.WriteFiles([FileOf("src/A.cs", Pending("src/A.cs", "A.One"), Pending("src/A.cs", "A.Two"), Pending("src/A.cs", "A.Three"))], _none)).IsSuccess);
        Assert.True((await build.Publish(new IndexMeta(CommitSha.From(new string('a', 40)), "main", _now, CodeIndexRules.SchemaVersion, "parser-1", LockSha: null, new IndexCounts(0, 0, 0)), _none)).IsSuccess);
    }

    // One publish of an embed run: copy the live index, write vectors, swap the pointer.
    private async Task EmbedOne(SqliteIndexStore store)
    {
        _time.Advance(TimeSpan.FromMilliseconds(1));
        await using var build = (await store.BeginBuild(_repo, incremental: true, _none)).Value;
        var candidate = Assert.Single((await build.EmbedCandidates(after: null, 1, _none)).Value);
        Assert.True((await build.WriteEmbeddings([Vector(candidate.Symbol)], _none)).IsSuccess);
        Assert.True((await build.Publish(build.Previous!.Meta, _none)).IsSuccess);
    }

    private static async Task<EmbeddingProgress> Counted(SqliteIndexStore store)
    {
        await using var build = (await store.BeginBuild(_repo, incremental: true, _none)).Value;
        return (await build.CountEmbeddings(_none)).Value;
    }
}
