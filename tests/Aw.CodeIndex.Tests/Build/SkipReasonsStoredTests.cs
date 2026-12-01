using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Testing;

namespace Aw.CodeIndex.Tests.Build;

/// <summary>A build keeps why it did not read a file (spec §4.2 'files.skip' and 'skipped_files'), so the file map can say it (#4837).</summary>
public sealed class SkipReasonsStoredTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static BuildHarness Arranged(string path, ParseOutcome? outcome, CodeIndexSettings? settings = null)
    {
        var parser = new FakeSymbolParser();
        _ = outcome is null ? parser : parser.With(path, outcome);
        var harness = new BuildHarness { Parser = parser, Settings = settings ?? CodeIndexSettings.Default };
        _ = harness.Snapshot.WithFile(BuildHarness.First, path, "class A");
        return harness;
    }

    private static async Task<FileSymbolsEntry> Entry(BuildHarness harness, string path)
    {
        var reader = (await harness.Store.OpenRead(BuildHarness.Name, Token)).Value;
        await using (reader.ConfigureAwait(false))
        {
            return (await reader.FileSymbols([path], Token)).Value.Single();
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_parser_skip_word_is_stored_on_the_file_row()
    {
        var harness = Arranged("src/Deep.cs", new ParseOutcome([], "too-deep"));

        _ = await harness.Build(BuildHarness.First, cancellationToken: Token);

        var stored = harness.Store.StoredFile(BuildHarness.Name, "src/Deep.cs")!;
        Assert.False(stored.Parsed);
        Assert.Equal("too-deep", stored.Skip);
        var entry = await Entry(harness, "src/Deep.cs");
        Assert.Equal(FileRead.ParseSkipped, entry.Read);
        Assert.Equal(new FileSkip("too-deep", Bytes: null), entry.Skip);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_quarantined_blob_is_stored_as_quarantined()
    {
        var harness = Arranged("src/Crash.cs", new ParseOutcome([Parsed.Class("A", 1)]));
        var blob = (await harness.Snapshot.Inventory(harness.Repo, BuildHarness.First, harness.Settings.SnapshotLimits(), Token)).Value.Files.Single().Blob;
        harness.Quarantine.Begin(BuildHarness.Name, blob);

        _ = await harness.Build(BuildHarness.First, cancellationToken: Token);

        var stored = harness.Store.StoredFile(BuildHarness.Name, "src/Crash.cs")!;
        Assert.False(stored.Parsed);
        Assert.Equal(FileSkipWords.Quarantined, stored.Skip);
        Assert.Equal(0, harness.Parser.Parsed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_missing_blob_is_stored_as_blob_missing()
    {
        var harness = Arranged("src/Gone.cs", new ParseOutcome([Parsed.Class("A", 1)]));
        _ = harness.Snapshot.WithUnreadableBlob(BuildHarness.First, "src/Gone.cs");

        _ = await harness.Build(BuildHarness.First, cancellationToken: Token);

        var stored = harness.Store.StoredFile(BuildHarness.Name, "src/Gone.cs")!;
        Assert.False(stored.Parsed);
        Assert.Equal(FileSkipWords.BlobMissing, stored.Skip);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_file_no_parser_handles_is_stored_as_no_parser_and_reads_as_not_indexed()
    {
        var harness = Arranged("src/app.ts", outcome: null);

        _ = await harness.Build(BuildHarness.First, cancellationToken: Token);

        var stored = harness.Store.StoredFile(BuildHarness.Name, "src/app.ts")!;
        Assert.False(stored.Parsed);
        Assert.Equal(FileSkipWords.NoParser, stored.Skip);
        var entry = await Entry(harness, "src/app.ts");
        Assert.Equal(FileRead.NotIndexed, entry.Read);
        Assert.Null(entry.Skip);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_read_file_has_no_skip()
    {
        var harness = Arranged("src/A.cs", new ParseOutcome([Parsed.Class("A", 1)]));

        _ = await harness.Build(BuildHarness.First, cancellationToken: Token);

        var stored = harness.Store.StoredFile(BuildHarness.Name, "src/A.cs")!;
        Assert.True(stored.Parsed);
        Assert.Null(stored.Skip);
        Assert.Equal(FileRead.Read, (await Entry(harness, "src/A.cs")).Read);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_snapshot_skip_of_a_code_path_is_stored_with_its_reason_and_size()
    {
        var harness = Arranged("src/Big.cs", outcome: null, CodeIndexSettings.Default with { MaxFileKB = 1 });
        _ = harness.Snapshot.WithFile(BuildHarness.First, "src/Big2.cs", new string('x', 2_048)).WithFile(BuildHarness.First, "logo.png", new string('x', 2_048));

        _ = await harness.Build(BuildHarness.First, cancellationToken: Token);

        Assert.Equal([new SkippedFile("src/Big2.cs", SkipReason.TooLarge, 2_048)], harness.Store.StoredSkippedFiles(BuildHarness.Name));
        Assert.Null(harness.Store.StoredFile(BuildHarness.Name, "src/Big2.cs"));
        var entry = await Entry(harness, "src/Big2.cs");
        Assert.Equal(FileRead.SnapshotSkipped, entry.Read);
        Assert.Equal(new FileSkip("too-large", 2_048), entry.Skip);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Skipped_files_are_rewritten_each_build()
    {
        var harness = Arranged("src/A.cs", new ParseOutcome([Parsed.Class("A", 1)]), CodeIndexSettings.Default with { MaxFileKB = 1 });
        _ = harness.Snapshot.WithFile(BuildHarness.First, "src/Big.cs", new string('x', 2_048));
        _ = harness.Snapshot.WithFile(BuildHarness.Second, "src/A.cs", "class A").WithFile(BuildHarness.Second, "src/Big.cs", "class Big");
        _ = await harness.Build(BuildHarness.First, cancellationToken: Token);
        Assert.Equal("src/Big.cs", Assert.Single(harness.Store.StoredSkippedFiles(BuildHarness.Name)).Path);

        _ = await harness.Build(BuildHarness.Second, cancellationToken: Token);

        Assert.Empty(harness.Store.StoredSkippedFiles(BuildHarness.Name));
        Assert.Equal(FileRead.NotIndexed, (await Entry(harness, "src/Big.cs")).Read);
    }
}
