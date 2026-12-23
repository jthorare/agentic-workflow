using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Values;
using Aw.CodeIndex.Features.BuildCodeIndex;
using Aw.CodeIndex.Testing;

namespace Aw.CodeIndex.Tests.Build;

// #5981: graphify read every code file of the repo on every build, though only the files no parser covers need it (38 of 20,131 in this repo). The tool now gets
// those files alone and runs again only when one of them, or the tool, changed. The tests count the tool's runs and the files of each run, over git, Roslyn and SQLite files.
public sealed class BuildCodeIndexGraphScopeTests
{
    private const string Worker = "namespace Demo; public sealed class Worker { public void Run() => Stop(); public void Stop() { } }\n";
    private const string FileA = "export function f() {\n  return g();\n}\n";
    private const string FileB = "export function g() {\n  return 1;\n}\n";

    // What a tool that read the whole repo would name: the TypeScript call, and the C# call the parser already stores.
    private static readonly GraphSnapshot _whole = new(
        [new GraphNode("src_a_f", "src/a.ts", "f", 1, 0), new GraphNode("src_b_g", "src/b.ts", "g", 1, 0), new GraphNode("cs_run", "src/Worker.cs", "Run", 1, 0), new GraphNode("cs_stop", "src/Worker.cs", "Stop", 1, 0)],
        [new GraphEdge("src_a_f", "src_b_g", "calls", "EXTRACTED", 2), new GraphEdge("cs_run", "cs_stop", "calls", "EXTRACTED", 1)]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static TempGitRepo Repo() => A.GitRepo().WithFile("src/Worker.cs", Worker).WithFile("src/a.ts", FileA).WithFile("src/b.ts", FileB).Build();

    private static async Task<BuildReport> Build(RealIndex index, CodeIndexRepo repo, CommitSha commit)
        => (await index.Service.Handle(new BuildCodeIndexRequest(repo, commit, new Progress<string>()), Token)).Value;

    private static async Task<SymbolRef> Find(RealIndex index, CodeIndexRepo repo, string name)
        => (await index.Facade.FindSymbols(RealIndex.ScopeOf(repo), new SymbolQuery(name, SymbolMatch.Exact, Repo: null), Token)).Value.Hits.Single().Ref;

    private static bool GraphifyEdgeOfWorker(string edge) => edge.Contains("Worker.cs", StringComparison.Ordinal) && edge.Contains(" graphify ", StringComparison.Ordinal);

    [Fact, Trait("Lane", "integration")]
    public async Task The_tool_gets_only_the_files_no_parser_covers()
    {
        using var git = Repo();
        var tool = new FakeGraphRunner { Graph = _whole };
        using var index = new RealIndex(graph: tool);
        var repo = git.AsRepo("web");

        var report = await Build(index, repo, git.Head);

        Assert.Equal(["src/a.ts", "src/b.ts"], Assert.Single(tool.Requests).Files.Select(f => f.Path).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal((LayerState.Ok, "2 symbols, 1 calls, 0 dropped"), (report.Layers.Single(l => l.Layer == LayerName.Graph).State, report.Layers.Single(l => l.Layer == LayerName.Graph).Detail));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_change_to_a_parsed_file_does_not_run_the_tool_again_and_the_graph_calls_stay()
    {
        using var git = Repo();
        var tool = new FakeGraphRunner { Graph = _whole };
        using var index = new RealIndex(graph: tool);
        var repo = git.AsRepo("web");
        _ = await Build(index, repo, git.Head);
        git.WriteFile("src/Worker.cs", Worker.Replace("public void Stop() { }", "public void Stop() => Go(); void Go() { }", StringComparison.Ordinal));
        var second = git.Commit("edit the C# file");

        _ = await Build(index, repo, second);

        var callers = (await index.Facade.Callers(RealIndex.ScopeOf(repo), await Find(index, repo, "g"), CallDepth.One, includeImplementations: false, Token)).Value;
        Assert.Equal(1, tool.Runs);
        var edge = Assert.Single(callers.Edges);
        Assert.Equal(("f", EdgeBasis.Graphify), (edge.Other!.Name, edge.Basis));
        Assert.Equal((2L, 1L), (await index.CountRows(repo.Name, "graph_nodes"), await index.CountRows(repo.Name, "graph_edges")));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_change_to_a_file_no_parser_covers_runs_the_tool_again_on_those_files()
    {
        using var git = Repo();
        var tool = new FakeGraphRunner { Graph = _whole };
        using var index = new RealIndex(graph: tool);
        var repo = git.AsRepo("web");
        _ = await Build(index, repo, git.Head);
        git.WriteFile("src/b.ts", FileB.Replace("return 1;", "return 2;", StringComparison.Ordinal));
        var second = git.Commit("edit b");

        _ = await Build(index, repo, second);

        Assert.Equal(2, tool.Runs);
        Assert.Equal(["src/a.ts", "src/b.ts"], tool.Requests[1].Files.Select(f => f.Path).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_repo_whose_every_file_a_parser_covers_never_runs_the_tool_and_the_layer_is_ok()
    {
        using var git = A.GitRepo().WithFile("src/Worker.cs", Worker).Build();
        var tool = new FakeGraphRunner { Graph = _whole };
        using var index = new RealIndex(graph: tool);
        var repo = git.AsRepo("api");

        var report = await Build(index, repo, git.Head);

        var layer = report.Layers.Single(l => l.Layer == LayerName.Graph);
        Assert.Equal(0, tool.Runs);
        Assert.Equal((LayerState.Ok, null, "0 files outside the parsers"), (layer.State, layer.Code, layer.Detail));
        Assert.Equal((0L, 0L), (await index.CountRows(repo.Name, "graph_nodes"), await index.CountRows(repo.Name, "graph_edges")));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Callers_of_a_parsed_symbol_come_from_the_parser_alone()
    {
        using var git = Repo();
        using var index = new RealIndex(graph: new FakeGraphRunner { Graph = _whole });
        var repo = git.AsRepo("web");

        _ = await Build(index, repo, git.Head);

        var callers = (await index.Facade.Callers(RealIndex.ScopeOf(repo), await Find(index, repo, "Stop"), CallDepth.One, includeImplementations: false, Token)).Value;
        var edge = Assert.Single(callers.Edges);
        Assert.Equal(("Run", EdgeBasis.Syntax), (edge.Other!.Name, edge.Basis));
        Assert.DoesNotContain(await index.Edges(repo.Name), e => GraphifyEdgeOfWorker(e));
    }

    // An index built before this change holds graph rows for every file and a graphify edge between two parsed symbols. Its first build under the new rule replaces all
    // of them: the old stamp is not the new one, so the tool runs, and the store step empties the graph tables and the graphify edges before it writes.
    [Fact, Trait("Lane", "integration")]
    public async Task An_index_with_whole_repo_graph_rows_moves_over_in_one_build_with_no_old_row_left()
    {
        using var git = Repo();
        var tool = new FakeGraphRunner { Graph = _whole };
        using var index = new RealIndex(graph: tool);
        var repo = git.AsRepo("web");
        _ = await Build(index, repo, git.Head);
        var (run, stop) = (await Find(index, repo, "Run"), await Find(index, repo, "Stop"));
        var meta = (await index.Store.ReadHeader(repo.Name, Token)).Value!.Meta;
        var old = (await index.Store.BeginBuild(repo.Name, incremental: true, Token)).Value;
        await using (old)
        {
            Assert.True((await old.AddEdges([new EdgeRecord(run, stop, "Stop", EdgeKind.Calls, EdgeBasis.Graphify, Confidence.Certain, 1, Candidates: 1)], Token)).IsSuccess);
            Assert.True((await old.ReplaceGraph(_whole, Token)).IsSuccess);
            Assert.True((await old.SetLayer(new LayerRecord(LayerName.Graph, git.Head.Value, LayerState.Ok, Code: null, "2 symbols, 2 calls, 0 dropped", meta.BuiltAt), Token)).IsSuccess);
            Assert.True((await old.Publish(meta, Token)).IsSuccess);
        }

        Assert.Contains(await index.Edges(repo.Name), e => GraphifyEdgeOfWorker(e));
        Assert.Equal((4L, 2L), (await index.CountRows(repo.Name, "graph_nodes"), await index.CountRows(repo.Name, "graph_edges")));
        git.WriteFile("README.md", "# web\n");
        var second = git.Commit("docs only");

        _ = await Build(index, repo, second);

        var edges = await index.Edges(repo.Name);
        Assert.Equal(2, tool.Runs);
        Assert.DoesNotContain(edges, e => GraphifyEdgeOfWorker(e));
        Assert.Contains(edges, e => e.Contains(" graphify ", StringComparison.Ordinal));
        Assert.Equal((2L, 1L), (await index.CountRows(repo.Name, "graph_nodes"), await index.CountRows(repo.Name, "graph_edges")));
    }
}
