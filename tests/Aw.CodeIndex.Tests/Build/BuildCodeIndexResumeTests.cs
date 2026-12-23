using System.Globalization;
using Aw.CodeIndex.Core;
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

    private static string TextOf(int file) => string.Create(CultureInfo.InvariantCulture, $"class F{file}");

    private static BuildHarness Arrange()
    {
        var harness = new BuildHarness();
        for (var i = 0; i < Files; i++)
        {
            _ = harness.Parser.With(PathOf(i), new ParseOutcome([]));
            _ = harness.Snapshot.WithFile(BuildHarness.First, PathOf(i), TextOf(i));
        }

        return harness;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stopped_first_build_is_no_index_and_the_next_one_reads_only_the_files_that_are_left()
    {
        var harness = Arrange();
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
    public async Task The_commit_may_move_between_the_tries()
    {
        var harness = Arrange();
        _ = harness.Snapshot.WithFile(BuildHarness.Second, PathOf(0), "class Changed");
        for (var i = 2; i < Files; i++)   // F001 is gone
        {
            _ = harness.Snapshot.WithFile(BuildHarness.Second, PathOf(i), TextOf(i));
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await harness.Build(BuildHarness.First, new StopAt(OneBatchRead, stop), stop.Token));
        var before = harness.Parser.Parsed;

        var report = await harness.Build(BuildHarness.Second, cancellationToken: Token);

        Assert.Equal([PathOf(0), PathOf(200)], harness.Parser.ParsedPaths.Skip(before).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal(Files - 1, report.Counts.Files);
        Assert.Equal(BuildHarness.Second, (await harness.Header())?.Meta.Commit);
    }

    // A stop of the control plane can end the git child first: the build then ends with an error, not with a cancellation.
    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_build_that_git_failed_keeps_the_files_it_had_read_stopped_or_not(bool stopped)
    {
        var harness = Arrange();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        harness.Snapshot.OnRead = _ =>
        {
            if (harness.Parser.Parsed < 200)
            {
                return null;
            }

            if (stopped)
            {
                stop.Cancel();
            }

            return CodeIndexErrors.RepoNotFound.With("git cat-file stopped");
        };
        var failed = await harness.TryBuild(BuildHarness.First, stop.Token);
        harness.Snapshot.OnRead = null;

        _ = await harness.Build(BuildHarness.First, cancellationToken: Token);

        Assert.Equal("SND-CODEIDX-002", failed.Error.Code);
        Assert.Equal([PathOf(200)], harness.Parser.ParsedPaths.Skip(200), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_build_whose_file_is_damaged_is_not_resumed()
    {
        var harness = Arrange();
        harness.Snapshot.OnRead = _ => harness.Parser.Parsed < 200 ? null : CodeIndexErrors.IndexDamaged.With("a page is torn");
        Assert.True((await harness.TryBuild(BuildHarness.First, Token)).IsError);
        harness.Snapshot.OnRead = null;

        _ = await harness.Build(BuildHarness.First, cancellationToken: Token);

        Assert.Equal(200 + Files, harness.Parser.Parsed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_build_that_a_bug_ended_is_not_resumed()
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

    [Theory, Trait("Lane", "integration")]
    [InlineData("resolving calls")]
    [InlineData("graph")]
    public async Task A_build_stopped_after_its_files_were_read_reads_none_again_and_leaves_the_same_index(string step)
    {
        using var git = A.GitRepo()
            .WithFile("src/A.cs", "namespace Shop;\n\npublic class A\n{\n    public void Run()\n    {\n        Stop();\n    }\n\n    public void Stop()\n    {\n    }\n}\n")
            .WithFile("src/a.ts", "export function placeOrder() {\n  return computeTotal();\n}\n")
            .WithFile("src/b.ts", "export function computeTotal() {\n  return 1;\n}\n")
            .Build();
        var graph = new GraphSnapshot(
            [new GraphNode("src_a_place", "src/a.ts", "placeOrder", 1, 0), new GraphNode("src_b_total", "src/b.ts", "computeTotal", 1, 0)],
            [new GraphEdge("src_a_place", "src_b_total", "calls", "EXTRACTED", 2)]);
        using var resumed = new RealIndex(graph: new FakeGraphRunner { Graph = graph });
        using var fresh = new RealIndex(graph: new FakeGraphRunner { Graph = graph });
        var repo = git.AsRepo("shop");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await resumed.Service.Handle(new BuildCodeIndexRequest(repo, git.Head, new StopAt(step, stop)), stop.Token));

        var lines = new Lines();
        var report = (await resumed.Service.Handle(new BuildCodeIndexRequest(repo, git.Head, lines), Token)).Value;
        var whole = (await fresh.Service.Handle(new BuildCodeIndexRequest(repo, git.Head, new Lines()), Token)).Value;

        Assert.Contains("resuming the interrupted build: 3 of 3 files are already read", lines.All, StringComparer.Ordinal);
        Assert.DoesNotContain(lines.All, static l => l.StartsWith("structure", StringComparison.Ordinal));
        Assert.Equal(whole.Counts, report.Counts);
        Assert.Equal(await fresh.Edges(repo.Name), await resumed.Edges(repo.Name));
        Assert.Equal(2, await resumed.CountRows(repo.Name, "graph_nodes"));
        Assert.Equal(1, await resumed.CountRows(repo.Name, "graph_edges"));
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
