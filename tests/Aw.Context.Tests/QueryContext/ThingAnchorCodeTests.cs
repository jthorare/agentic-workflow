using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Core.Results;
using Aw.Context.Core.Symbols;
using Aw.Context.Features.QueryContext;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Graph;
using Aw.Context.Testing.Linking;
using Aw.Context.Testing.Records;
using Aw.Context.Testing.Symbols;
using Aw.Context.Testing.Vectors;
using Aw.Kernel.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.QueryContext;

/// <summary>#3215: a question that anchors on a thing lists the code that writes the thing before the code implementing the thing's readers.</summary>
public sealed class ThingAnchorCodeTests
{
    private const string Thing = "thing:events";
    private const string Catalog = "src/Core/EventCatalog.cs";
    private const string Types = "src/Core/EventTypes.cs";
    private const string View = "src/A/LedgerView.cs";
    private const string Both = "src/B/EventFeed.cs";

    private static readonly ContextRepoName _api = ContextRepoName.From("api");

    private static GraphSnapshot Graph() => new GraphBuilder()
        .Node(Thing, "events")
        .Node("feature:ledger.view", "ledger view")
        .Edge("feature:ledger.view", EdgeType.Reads, Thing)
        .Edge("code:" + View, EdgeType.Implements, "feature:ledger.view", provenance: Provenance.Deterministic)
        .Edge("code:" + Catalog, EdgeType.Writes, Thing, provenance: Provenance.Deterministic)
        .Edge("code:" + Types, EdgeType.Writes, Thing, provenance: Provenance.Deterministic)
        .Edge("code:" + Both, EdgeType.Writes, Thing, provenance: Provenance.Deterministic)
        .Edge("code:" + Both, EdgeType.Implements, "feature:ledger.view", provenance: Provenance.Deterministic)
        .Build();

    private static FakeCodeSymbolSource Index() =>
        new([new FakeIndexedRepo(_api, CodeIndexState.Ok, "0a1b2c3d4e5f60718293a4b5c6d7e8f901234567",
            [new SymbolSite($"{Catalog}#EventCatalog", "EventCatalog", "class", Catalog, StartLine: 1, EndLine: 20, Signature: null, Exported: true)], [])]);

    private static async Task<ContextResult> Ask(string text)
    {
        var clock = new FakeTimeProvider();
        var recordStore = new FakeRecordStore();
        var pipeline = new QueryPipeline(new FakeScrubberFactory(), new SequentialIdGenerator(), clock, new FakeIntentStore(), new FakeModelPort(),
            new RecordSearch(new FakeLexicalLeg(), recordStore, new FakeQueryEmbedder(), new FakeVectorMatrixCache(recordStore), new FakeVectorScan()));
        var scope = new ContextScope(Settings: null, [new ContextRepo(_api, "/repos/api")], new ContextCaller(ContextCallerKind.Human, Repo: null, ContextClient.Cli));
        var graph = Graph();
        var version = new MapVersion(1, _api, Commit: null, KeyVersion: 1, DateTimeOffset.UnixEpoch, MapVersionStatus.Current);
        var map = new VisibleMap(new MapSnapshot(version, graph, []), graph);
        var inputs = new PipelineInputs(new FixedMap(map), new FixedSources([]), Concept: null, Code: Index());

        return (await pipeline.Run(new QueryContextRequest(new ContextQuery(text), scope), inputs, TestContext.Current.CancellationToken)).Value;
    }

    private static string[] CodeNodes(ContextResult result) => [.. result.Sections.Where(s => s.Name == "code").SelectMany(s => s.Items).Select(i => i.Node ?? string.Empty)];

    [Fact, Trait("Lane", "unit")]
    public async Task A_thing_anchor_lists_the_code_that_writes_the_thing_before_its_readers_code()
    {
        var result = await Ask("add a new event");

        Assert.Contains(Thing, result.Anchors, StringComparer.Ordinal);
        var nodes = CodeNodes(result);
        Assert.Equal(["code:" + Both, "code:" + Catalog, "code:" + Types, "code:" + View], nodes.Take(4), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_writer_that_also_implements_a_reader_feature_is_listed_once_with_both_reasons()
    {
        var result = await Ask("add a new event");

        var item = Assert.Single(result.Sections.Where(s => s.Name == "code").SelectMany(s => s.Items), i => string.Equals(i.Node, "code:" + Both, StringComparison.Ordinal));
        Assert.Contains("writes→" + Thing, item.Why, StringComparison.Ordinal);
        Assert.Contains("implements→feature:ledger.view", item.Why, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_file_the_code_leg_also_finds_is_listed_once()
    {
        var nodes = CodeNodes(await Ask("add a new event"));

        _ = Assert.Single(nodes, n => string.Equals(n, "code:" + Catalog, StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_feature_anchor_lists_only_the_code_implementing_it()
    {
        var result = await Ask("the ledger view");

        Assert.Contains("feature:ledger.view", result.Anchors, StringComparer.Ordinal);
        var nodes = CodeNodes(result);
        Assert.Contains("code:" + View, nodes, StringComparer.Ordinal);
        Assert.DoesNotContain("code:" + Catalog, nodes, StringComparer.Ordinal);
        Assert.DoesNotContain("code:" + Types, nodes, StringComparer.Ordinal);
    }
}
