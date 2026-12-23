using System.Globalization;
using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Features.BuildCodeIndex;
using Aw.CodeIndex.Testing;

namespace Aw.CodeIndex.Tests.Build;

/// <summary>A build that a restart stopped goes on from the files it had read (issue 5680). A build writes 200 files at a time, so 201 files are two batches.</summary>
public sealed class BuildCodeIndexResumeTests
{
    private const int Files = 201;
    private const string OneBatchRead = "structure 200 of 201 files";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string PathOf(int file) => string.Create(CultureInfo.InvariantCulture, $"src/F{file:D3}.cs");

    [Fact, Trait("Lane", "unit")]
    public async Task A_stopped_first_build_is_no_index_and_the_next_one_reads_only_the_files_that_are_left()
    {
        var harness = new BuildHarness();
        for (var i = 0; i < Files; i++)
        {
            _ = harness.Parser.With(PathOf(i), new ParseOutcome([]));
            _ = harness.Snapshot.WithFile(BuildHarness.First, PathOf(i), string.Create(CultureInfo.InvariantCulture, $"class F{i}"));
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await harness.Build(BuildHarness.First, new StopAt(OneBatchRead, stop), stop.Token));
        var before = harness.Parser.Parsed;
        Assert.Null(await harness.Header());

        var lines = new Lines();
        var report = await harness.Build(BuildHarness.First, lines, Token);

        Assert.Equal(200, before);
        Assert.Equal([PathOf(200)], harness.Parser.ParsedPaths.Skip(before), StringComparer.Ordinal);
        Assert.Equal(Files, report.Counts.Files);
        Assert.Contains("resuming the interrupted build: 200 of 201 files are already read", lines.All, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_build_that_failed_is_not_resumed()
    {
        var harness = new BuildHarness();
        _ = harness.Parser.With("src/A.cs", new ParseOutcome([]));
        _ = harness.Snapshot.WithFile(BuildHarness.First, "src/A.cs", "class A");
        harness.Parser.OnParse = static _ => throw new InvalidOperationException("a bug");
        _ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await harness.Build(BuildHarness.First, cancellationToken: Token));
        harness.Parser.OnParse = null;

        var lines = new Lines();
        _ = await harness.Build(BuildHarness.First, lines, Token);

        Assert.DoesNotContain(lines.All, static l => l.StartsWith("resuming", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_resumed_build_over_the_real_store_leaves_the_same_index_as_one_that_was_never_stopped()
    {
        var builder = A.GitRepo();
        for (var i = 0; i < Files; i++)
        {
            // each file calls the next one, so an edge crosses the point where the build stopped
            _ = builder.WithFile(PathOf(i), string.Create(CultureInfo.InvariantCulture, $"namespace Shop;\n\npublic class F{i}\n{{\n    public void M{i}()\n    {{\n        M{(i + 1) % Files}();\n    }}\n}}\n"));
        }

        using var git = builder.Build();
        using var resumed = new RealIndex();
        using var fresh = new RealIndex();
        var repo = git.AsRepo("shop");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await resumed.Service.Handle(new BuildCodeIndexRequest(repo, git.Head, new StopAt(OneBatchRead, stop)), stop.Token));
        Assert.Equal(IndexState.Missing, (await resumed.Facade.Status(RealIndex.ScopeOf(repo), Token)).Value.Repos.Single().State);

        var lines = new Lines();
        var report = (await resumed.Service.Handle(new BuildCodeIndexRequest(repo, git.Head, lines), Token)).Value;
        var whole = (await fresh.Service.Handle(new BuildCodeIndexRequest(repo, git.Head, new Lines()), Token)).Value;

        Assert.Contains("structure 1 of 1 files", lines.All, StringComparer.Ordinal);
        Assert.Equal(whole.Counts, report.Counts);
        Assert.Equal(await fresh.Edges(repo.Name), await resumed.Edges(repo.Name));
    }
}
