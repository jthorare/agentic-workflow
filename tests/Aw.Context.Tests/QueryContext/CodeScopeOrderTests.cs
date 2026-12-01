using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Core.Results;
using Aw.Context.Features.QueryContext;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Graph;
using Aw.Context.Testing.Linking;
using Aw.Context.Testing.Records;
using Aw.Context.Testing.Vectors;
using Aw.Kernel.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.QueryContext;

/// <summary>The 'code' section of a node question (#2974): one plain sentence of why per file, the cascade depth, and best-first order.</summary>
public sealed class CodeScopeOrderTests
{
    private const string Anchor = "feature:app.sessions";
    private const string Near = "feature:app.tab-grouping";
    private const string Far = "feature:app.window-restore";

    private static GraphSnapshot Chain(string nearFile, string farFile)
    {
        var decision = new DecisionRow(RecordKey.From("linear:issue/0e5a1b00-0000-4000-8000-000000000201"), "tabs group by window", "Group tabs by window");
        var graph = new GraphBuilder()
            .Node(Anchor, "Sessions").Node(Near, "Tab grouping").Node(Far, "Window restore")
            .Edge("surface:screen/sessions", EdgeType.PartOf, Anchor)
            .Edge("action:sessions.save", EdgeType.On, "surface:screen/sessions")
            .Edge("action:sessions.save", EdgeType.Writes, "thing:session-list")
            .Edge("surface:screen/tabs", EdgeType.PartOf, Near)
            .Edge("action:tabs.group", EdgeType.On, "surface:screen/tabs")
            .Edge("action:tabs.group", EdgeType.Reads, "thing:session-list")
            .Edge("action:tabs.group", EdgeType.Writes, "thing:tab-groups")
            .Edge("surface:screen/windows", EdgeType.PartOf, Far)
            .Edge("action:windows.restore", EdgeType.On, "surface:screen/windows")
            .Edge("action:windows.restore", EdgeType.Reads, "thing:tab-groups")
            .Edge(nearFile, EdgeType.Implements, Near, provenance: Provenance.Deterministic)
            .Edge(farFile, EdgeType.Implements, Far, provenance: Provenance.Deterministic)
            .Edge(decision.ToKey().Value, EdgeType.Decides, Near)
            .Build();
        return graph with { Decisions = [decision] };
    }

    private static async Task<ResultSection> Code(GraphSnapshot graph)
    {
        var version = new MapVersion(7, ContextRepoName.From("app"), Commit: null, KeyVersion: 1, DateTimeOffset.UnixEpoch, MapVersionStatus.Current);
        var map = new VisibleMap(new MapSnapshot(version, graph, []), graph);
        var recordStore = new FakeRecordStore();
        var pipeline = new QueryPipeline(new FakeScrubberFactory(), new SequentialIdGenerator(), new FakeTimeProvider(), new FakeIntentStore(), new FakeModelPort(),
            new RecordSearch(new FakeLexicalLeg(), recordStore, new FakeQueryEmbedder(), new FakeVectorMatrixCache(recordStore), new FakeVectorScan()));
        var repo = new ContextRepo(ContextRepoName.From("app"), "/repos/app");
        var scope = new ContextScope(Settings: null, [repo], new ContextCaller(ContextCallerKind.Human, Repo: null, ContextClient.Cli));
        var inputs = new PipelineInputs(new FixedMap(map), new FixedSources([]));

        var result = (await pipeline.Run(new QueryContextRequest(new ContextQuery(Text: null, Node: Anchor), scope), inputs, TestContext.Current.CancellationToken)).Value;

        return result.Sections.Single(s => s.Name == "code");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_depth_1_file_sorts_above_a_depth_2_file_whatever_their_paths()
    {
        var code = await Code(Chain(nearFile: "code:src/z-tabs.cs", farFile: "code:src/a-windows.cs"));

        Assert.Equal(["code:src/z-tabs.cs", "code:src/a-windows.cs"], code.Items.Select(i => i.Node), StringComparer.Ordinal);
        Assert.Equal([1, 2], code.Items.Select(i => i.Depth));
        Assert.True(code.Items[0].Score > code.Items[1].Score);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_reason_is_one_sentence_with_the_features_title_and_the_decisions_title_not_the_key()
    {
        var code = await Code(Chain(nearFile: "code:src/z-tabs.cs", farFile: "code:src/a-windows.cs"));

        Assert.Equal(["implements Tab grouping, decided by Group tabs by window"], code.Items[0].Why, StringComparer.Ordinal);
        Assert.Equal(["implements Window restore"], code.Items[1].Why, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Files_at_the_same_depth_and_anchor_rank_tie_break_by_path()
    {
        var graph = Chain(nearFile: "code:src/b.cs", farFile: "code:src/unused.cs");
        var also = new GraphEdge(NodeKey.From("code:src/a.cs"), NodeKey.From(Near), EdgeType.Implements, Provenance.Deterministic);
        var code = await Code(graph with { Edges = [.. graph.Edges, also] });

        Assert.Equal(["code:src/a.cs", "code:src/b.cs"], code.Items.Where(i => i.Depth == 1).Select(i => i.Node), StringComparer.Ordinal);
    }
}
