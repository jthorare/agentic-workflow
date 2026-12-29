using System.Globalization;
using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Embedding;
using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Values;
using Aw.CodeIndex.Features.EmbedCodeIndex;
using Aw.CodeIndex.Infrastructure.Store;
using Aw.CodeIndex.Testing;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.CodeIndex.Tests.Build;

/// <summary>What an embed run does to the index files (issue 6335): the whole index is copied and checked once per run, not once per batch.</summary>
[Lane(TestLane.Integration)]
public sealed partial class EmbedRunFilesTests : IDisposable
{
    private const int SymbolsPerFile = 512;

    private static readonly RepoName _repo = RepoName.From("fixture");
    private static readonly DateTimeOffset _now = new(2026, 10, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly string _root = Directory.CreateTempSubdirectory("aw-codeindex-embed-").FullName;
    private readonly FakeTimeProvider _time = new(_now);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task A_run_over_three_batches_copies_and_checks_the_whole_index_once()
    {
        await PublishPending(Store(), 9_000);
        var store = Store();
        var (copies, checks) = (0, 0);
        store.Checking = () => checks++;
        store.BuildFileCopied = _ => copies++;

        var response = await Embed(store, new FakeEmbedder(), Token);

        Assert.Equal((9_000, LayerState.Ok), (response.Embedded, response.Embeddings));
        Assert.Equal((1, 1), (copies, checks));
    }

    private SqliteIndexStore Store() => new(_root, _time, new InProcessRepoIndexLock());

    private async Task<EmbedCodeIndexResponse> Embed(SqliteIndexStore store, IEmbedder embedder, CancellationToken cancellationToken)
        => (await TryEmbed(store, embedder, cancellationToken)).Value;

    private async Task<Result<EmbedCodeIndexResponse>> TryEmbed(SqliteIndexStore store, IEmbedder embedder, CancellationToken cancellationToken)
        => await new EmbedCodeIndexService(store, new EmbeddingsLayer(embedder, _time), _time)
            .Handle(new EmbedCodeIndexRequest(new CodeIndexRepo(_repo, _root, CodeIndexSettings.Default), new Progress<string>()), cancellationToken);

    private static async Task PublishPending(SqliteIndexStore store, int count)
    {
        await using var build = (await store.BeginBuild(_repo, incremental: false, Token)).Value;
        var files = Enumerable.Range(0, count).Chunk(SymbolsPerFile).Select(static (numbers, file) => FileOf(string.Create(CultureInfo.InvariantCulture, $"src/F{file}.cs"), numbers));
        Assert.True((await build.WriteFiles([.. files], Token)).IsSuccess);
        Assert.True((await build.Publish(Meta(), Token)).IsSuccess);
    }

    private static IndexMeta Meta() => new(CommitSha.From(new string('a', 40)), "main", _now, CodeIndexRules.SchemaVersion, "parser-1", LockSha: null, new IndexCounts(0, 0, 0));

    private static FileRecord FileOf(string path, int[] numbers) => new(path, "blob-" + path, 10, "csharp", Parsed: true, [.. numbers.Select(n => Pending(path, n))]);

    private static SymbolRecord Pending(string path, int number)
    {
        var name = "M" + number.ToString("D5", CultureInfo.InvariantCulture);
        return new(SymbolRef.From($"fixture:{path}#{name}"), name, name, SymbolKind.Method, Arity: 0, StartLine: 1, EndLine: 5, Exported: true, Utility: false, "void " + name + "()", "shape", TokenCount: 10, Complexity: 1, MinHash: default, [], "return;", []);
    }
}
