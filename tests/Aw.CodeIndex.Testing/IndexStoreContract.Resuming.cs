using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Xunit;

namespace Aw.CodeIndex.Testing;

public abstract partial class IndexStoreContract
{
    private const string Stamp = "parser-1:aaaa";
    private const string NewStamp = "parser-2:aaaa";

    /// <summary>A kept first build is never readable, and the next one goes on from its files and publishes them.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_kept_build_is_never_served_and_the_next_one_continues_it()
    {
        var store = Create();
        await Interrupt(store, Stamp, FileOf("src/A.cs", SymbolOf("src/A.cs", "A.Run")));

        Expect.That(Ok(await store.ReadHeader(Repo, _none), "reading the header") is null, "an interrupted build is no index");
        Fails(await store.OpenRead(Repo, _none), "SND-CODEIDX-013", "opening an interrupted build");
        var next = await Resume(store, Stamp);
        await using (next)
        {
            Expect.That(next.Resumed && !next.Incremental && next.Previous is null, "the next build is the interrupted one");
            Expect.That((await Blobs(next)).SequenceEqual(["blob-src/A.cs"], StringComparer.Ordinal), "and holds the file it had read");
            Succeeds(await next.Publish(Meta(), _none), "and publishes");
        }

        await ExpectOnlyRun(store);
        var after = await Resume(store, Stamp);
        await using (after)
        {
            Expect.That(!after.Resumed && after.Incremental, "a published build is not resumed again");
        }
    }

    /// <summary>A build that was not kept (it failed) is dropped.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_build_disposed_without_keep_is_not_resumed()
    {
        var store = Create();
        var failed = await Resume(store, Stamp);
        Succeeds(await failed.WriteFiles([FileOf("src/A.cs")], _none), "writing");
        await failed.DisposeAsync();

        var next = await Resume(store, Stamp);
        await using (next)
        {
            Expect.That(!next.Resumed && (await Blobs(next)).Length == 0, "the next build starts from nothing");
        }
    }

    /// <summary>Files read by another parser are not carried on.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_kept_build_of_another_stamp_is_dropped()
    {
        var store = Create();
        await Interrupt(store, Stamp, FileOf("src/A.cs"));

        var next = await Resume(store, NewStamp);
        await using (next)
        {
            Expect.That(!next.Resumed && (await Blobs(next)).Length == 0, "another stamp starts from nothing");
        }
    }

    /// <summary>A rebuild under a new stamp tells the files it read again from the ones it only copied, and goes on after the live index was replaced.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_kept_rebuild_under_a_new_stamp_knows_which_files_it_has_read_again()
    {
        var store = Create();
        await PublishStamped(store, Stamp, FileOf("src/A.cs"), FileOf("src/B.cs"));
        await Interrupt(store, NewStamp, FileOf("src/A.cs"));
        await Republish(store);

        var next = await Resume(store, NewStamp);
        await using (next)
        {
            Expect.That(next.Resumed, "every file is read again, so the live index it was copied from does not matter");
            Expect.That((await Blobs(next)).SequenceEqual(["blob-src/A.cs", ""], StringComparer.Ordinal), "a file only copied has no blob");
        }
    }

    /// <summary>A build that carries rows of the live index is resumed while that index is live, and dropped once an embed run replaced it: its vectors are newer.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_kept_incremental_build_is_resumed_only_while_the_index_it_copied_is_live()
    {
        var store = Create();
        await PublishStamped(store, Stamp, FileOf("src/A.cs"));
        await Interrupt(store, Stamp, FileOf("src/B.cs"));

        var same = await Resume(store, Stamp);
        Expect.That(same.Resumed && (await Blobs(same)).SequenceEqual(["blob-src/A.cs", "blob-src/B.cs"], StringComparer.Ordinal), "it goes on with the carried and the new file");
        same.Keep();
        await same.DisposeAsync();
        await Republish(store);

        var next = await Resume(store, Stamp);
        await using (next)
        {
            Expect.That(!next.Resumed && next.Incremental, "after a publish it starts from the live index");
            Expect.That((await Blobs(next)).SequenceEqual(["blob-src/A.cs"], StringComparer.Ordinal), "and holds only the live files");
        }
    }

    private static async Task<IIndexBuild> Resume(IIndexStore store, string stamp)
        => Ok(await store.ResumeOrBegin(Repo, stamp, _none), "a build starts or resumes");

    private static async Task Interrupt(IIndexStore store, string stamp, params FileRecord[] files)
    {
        var build = await Resume(store, stamp);
        Succeeds(await build.WriteFiles(files, _none), "writing");
        build.Keep();
        await build.DisposeAsync();
    }

    private static async Task PublishStamped(IIndexStore store, string stamp, params FileRecord[] files)
    {
        var build = await Resume(store, stamp);
        await using (build)
        {
            Succeeds(await build.WriteFiles(files, _none), "writing");
            Succeeds(await build.SetLayer(new LayerRecord(LayerName.Structure, stamp, LayerState.Ok, Code: null, "ok", BuiltAt), _none), "recording the structure layer");
            Succeeds(await build.Publish(Meta(), _none), "publishing");
        }
    }

    // what an embed run's chunk does: a copy of the live index, published again
    private static async Task Republish(IIndexStore store)
    {
        var chunk = await Begin(store, incremental: true);
        await using (chunk)
        {
            Expect.That(!chunk.Resumed && chunk.Previous is not null, "an embed run copies the live index, never an interrupted build");
            Succeeds(await chunk.Publish(Meta(), _none), "publishing");
        }
    }

    private static async Task<string[]> Blobs(IIndexBuild build)
        => [.. Ok(await build.StoredFiles(_none), "reading stored files").Select(f => f.Blob)];
}
