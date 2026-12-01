using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;
using Xunit;

namespace Aw.CodeIndex.Testing;

public abstract partial class IndexStoreContract
{
    /// <summary>A path is read back as read, parse-skipped with its word, not read by a parser, or unknown (spec §4.2 'files.skip').</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task File_symbols_say_what_the_index_read_of_each_file()
    {
        var store = Create();
        _ = await Publish(
            store,
            [
                FileOf("src/A.cs", SymbolOf("src/A.cs", "A.Run")),
                FileOf("src/Empty.cs"),
                FileOf("src/Deep.cs") with { Parsed = false, Skip = "too-deep" },
                FileOf("src/Ts.cs") with { Parsed = false, Skip = FileSkipWords.NoParser },
            ]);

        var reader = await Reader(store);
        await using (reader)
        {
            var entries = Ok(await reader.FileSymbols(["src/A.cs", "src/Empty.cs", "src/Deep.cs", "src/Ts.cs", "src/none.cs"], _none), "listing");

            Expect.That(entries.Select(e => e.Read).SequenceEqual([FileRead.Read, FileRead.Read, FileRead.ParseSkipped, FileRead.NotIndexed, FileRead.NotIndexed]), "a parsed file is read, a parser skip is parse-skipped, a path no parser handles and an unknown path are not indexed");
            Expect.That(entries[2].Skip == new FileSkip("too-deep", Bytes: null), "a parse skip carries the stored word and no size");
            Expect.That(entries[0].Skip is null && entries[1].Skip is null && entries[3].Skip is null && entries[4].Skip is null, "nothing else carries a skip");
        }
    }

    /// <summary>Snapshot-skipped code files read back with reason and size; the next build replaces them whole.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Skipped_files_round_trip_and_replace()
    {
        var store = Create();
        var first = await Begin(store, incremental: false);
        await using (first)
        {
            Succeeds(await first.WriteFiles([FileOf("src/A.cs", SymbolOf("src/A.cs", "A.Run"))], _none), "writing a file");
            Succeeds(await first.WriteSkippedFiles([new SkippedFile("src/Big.cs", SkipReason.TooLarge, 5_242_880), new SkippedFile("src/link.cs", SkipReason.Symlink, Size: null)], _none), "writing the skipped files");
            Succeeds(await first.Publish(Meta(), _none), "publishing");
        }

        var reader = await Reader(store);
        await using (reader)
        {
            var entries = Ok(await reader.FileSymbols(["src/Big.cs", "src/link.cs", "src/A.cs"], _none), "listing");

            Expect.That(entries.Take(2).All(e => e.Read == FileRead.SnapshotSkipped && e.Symbols.Count == 0), "a skipped file is snapshot-skipped and has no symbols");
            Expect.That(entries[0].Skip == new FileSkip("too-large", 5_242_880), "a too-large file carries its size");
            Expect.That(entries[1].Skip == new FileSkip("symlink", Bytes: null), "a symlink has no size");
            Expect.That(entries[2] is { Read: FileRead.Read, Skip: null }, "a read file carries no skip");
        }

        var second = await Begin(store, incremental: true);
        await using (second)
        {
            Succeeds(await second.WriteSkippedFiles([new SkippedFile("src/Other.cs", SkipReason.Denied, 12)], _none), "writing the skipped files again");
            Succeeds(await second.Publish(Meta(), _none), "publishing again");
        }

        var later = await Reader(store);
        await using (later)
        {
            var entries = Ok(await later.FileSymbols(["src/Big.cs", "src/Other.cs"], _none), "listing again");

            Expect.That(entries[0] is { Read: FileRead.NotIndexed, Skip: null }, "a row the second build did not write is gone");
            Expect.That(entries[1].Skip == new FileSkip("denied", 12), "the second build's row is there");
        }
    }
}
