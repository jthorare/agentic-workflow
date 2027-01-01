using System.Diagnostics;
using System.Globalization;
using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Embedding;
using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Values;
using Aw.CodeIndex.Features.EmbedCodeIndex;
using Aw.CodeIndex.Infrastructure.Store;
using Aw.Kernel;

namespace Aw.CodeIndex.Tests.Build;

// The measurement of issue 6335, run by hand: one embed run of 8 batches over a made-up index of about 150 MB, with an embedder that costs
// nothing, so what is left is the store's own work. It prints the time and the bytes this process wrote to disk, and appends both to
// aw-embed-copy-cost.txt in the temp folder.
public sealed class EmbedCopyCostHeavyTests(ITestOutputHelper output)
{
    private const int Batches = 8;
    private const int SymbolsPerFile = 256;

    private static readonly RepoName _repo = RepoName.From("cost");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "heavy")]
    public async Task The_time_and_the_bytes_of_one_embed_run_on_a_made_up_index()
    {
        var root = Directory.CreateTempSubdirectory("aw-embed-cost-").FullName;
        try
        {
            var store = new SqliteIndexStore(root, TimeProvider.System, new InProcessRepoIndexLock());
            await PublishMadeUp(store);
            var size = new DirectoryInfo(root).GetFiles("*.db").Sum(static f => f.Length);
            var service = new EmbedCodeIndexService(store, new EmbeddingsLayer(new WideEmbedder(), TimeProvider.System), TimeProvider.System);
            var written = BytesWritten();
            var watch = Stopwatch.StartNew();

            var response = (await service.Handle(new EmbedCodeIndexRequest(new CodeIndexRepo(_repo, root, CodeIndexSettings.Default), new Progress<string>()), Token)).Value;

            var line = string.Create(CultureInfo.InvariantCulture, $"index {size / 1_000_000} MB, {Batches} batches: {watch.Elapsed.TotalSeconds:F1} s, {(BytesWritten() - written) / 1_000_000} MB written");
            output.WriteLine(line);
            await File.AppendAllTextAsync(Path.Combine(Path.GetTempPath(), "aw-embed-copy-cost.txt"), line + "\n", Token);
            Assert.Equal(LayerState.Ok, response.Embeddings);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Vectors as long as the pinned model's (768 numbers), since what an embed run writes grows with them.</summary>
    private sealed class WideEmbedder : IEmbedder
    {
        public string ModelFor(EmbeddingsSettings settings) => "wide";

        public string IdentityFor(EmbeddingsSettings settings) => "wide";

        public ValueTask<Result<Unit>> Probe(EmbeddingsSettings settings, CancellationToken cancellationToken) => ValueTask.FromResult<Result<Unit>>(Unit.Value);

        public ValueTask<Result<IReadOnlyList<ReadOnlyMemory<float>>>> Embed(EmbeddingsSettings settings, IReadOnlyList<string> texts, CancellationToken cancellationToken)
            => ValueTask.FromResult(Results.Success<IReadOnlyList<ReadOnlyMemory<float>>>([.. texts.Select(static t => (ReadOnlyMemory<float>)Enumerable.Repeat((float)t.Length, 768).ToArray())]));
    }

    private static async Task PublishMadeUp(SqliteIndexStore store)
    {
        var body = new string('x', 4_000);
        await using var build = (await store.BeginBuild(_repo, incremental: false, Token)).Value;
        for (var file = 0; file < Batches * CodeIndexRules.EmbedPageSize / SymbolsPerFile; file++)
        {
            var path = string.Create(CultureInfo.InvariantCulture, $"src/F{file}.cs");
            List<SymbolRecord> symbols = [.. Enumerable.Range(0, SymbolsPerFile).Select(i => Made(path, string.Create(CultureInfo.InvariantCulture, $"F{file}.M{i}"), body))];
            Assert.True((await build.WriteFiles([new FileRecord(path, "blob-" + path, 10, "csharp", Parsed: true, symbols)], Token)).IsSuccess);
        }

        var meta = new IndexMeta(CommitSha.From(new string('a', 40)), "main", DateTimeOffset.UnixEpoch, CodeIndexRules.SchemaVersion, "parser-1", LockSha: null, new IndexCounts(0, 0, 0));
        Assert.True((await build.Publish(meta, Token)).IsSuccess);
    }

    private static SymbolRecord Made(string file, string qualified, string body)
        => new(SymbolRef.From($"cost:{file}#{qualified}"), qualified, qualified, SymbolKind.Method, Arity: 0, StartLine: 1, EndLine: 5, Exported: true, Utility: false, "void M()", "shape", TokenCount: 10, Complexity: 1, MinHash: default, [], body, []);

    // What this process wrote to disk so far: Linux counts it in /proc, macOS in the process's resource usage (read through python3).
    private static long BytesWritten()
    {
        if (OperatingSystem.IsLinux())
        {
            var field = File.ReadLines("/proc/self/io").First(static l => l.StartsWith("write_bytes:", StringComparison.Ordinal));
            return long.Parse(field.AsSpan("write_bytes:".Length), CultureInfo.InvariantCulture);
        }

        const string Read = """
            import ctypes, struct, sys
            usage = ctypes.create_string_buffer(512)
            ctypes.CDLL('/usr/lib/libproc.dylib').proc_pid_rusage(int(sys.argv[1]), 2, usage)
            print(struct.unpack_from('<Q', usage.raw, 152)[0])
            """;
        var start = new ProcessStartInfo("python3", ["-I", "-c", Read, Environment.ProcessId.ToString(CultureInfo.InvariantCulture)]) { RedirectStandardOutput = true, UseShellExecute = false };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("python3 did not start.");
        var text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return long.Parse(text, NumberStyles.Integer | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture);
    }
}
