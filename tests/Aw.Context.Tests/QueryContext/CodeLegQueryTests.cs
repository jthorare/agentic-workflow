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

/// <summary>#3215: a text query whose words anchor on no map node still lists the code files whose symbols or paths carry those words, from the code index.</summary>
public sealed class CodeLegQueryTests
{
    private const string Catalog = "src/Core/Events/EventCatalog.cs";
    private const string LedgerEvent = "src/Core/Ledger/LedgerEvent.cs";
    private const string LedgerWriter = "src/Infra/Ledger/LedgerWriter.cs";
    private const string AddHandler = "src/Infra/AddHandler.cs";
    private const string Billing = "src/Billing/BillingReport.cs";

    private static readonly ContextRepoName _api = ContextRepoName.From("api");

    private static SymbolSite Site(string path, string name) => new($"{path}#{name}", name, "class", path, StartLine: 1, EndLine: 20, Signature: null, Exported: true);

    private static FakeCodeSymbolSource Index(CodeIndexState state = CodeIndexState.Ok) =>
        new([new FakeIndexedRepo(_api, state, state == CodeIndexState.Ok ? "0a1b2c3d4e5f60718293a4b5c6d7e8f901234567" : null,
            [Site(Catalog, "EventCatalog"), Site(Catalog, "EventCatalogEntry"), Site(LedgerEvent, "LedgerEvent"), Site(LedgerWriter, "LedgerWriter"), Site(AddHandler, "AddHandler"), Site(Billing, "BillingReport")], [])]);

    private static GraphSnapshot Graph() => new GraphBuilder()
        .Node("feature:ledger.events", "ledger event")
        .Edge(string.Concat("code:", LedgerWriter), EdgeType.Implements, "feature:ledger.events", provenance: Provenance.Deterministic)
        .Build();

    private static async Task<ContextResult> Ask(string text, ICodeSymbolSource? code, string? concept = null)
    {
        var clock = new FakeTimeProvider();
        var recordStore = new FakeRecordStore();
        var pipeline = new QueryPipeline(new FakeScrubberFactory(), new SequentialIdGenerator(), clock, new FakeIntentStore(), new FakeModelPort(),
            new RecordSearch(new FakeLexicalLeg(), recordStore, new FakeQueryEmbedder(), new FakeVectorMatrixCache(recordStore), new FakeVectorScan()));
        var repo = new ContextRepo(_api, "/repos/api") { Concepts = [ConceptPin.Of(ConceptId.From("billing"), "Billing", summary: null, features: null, paths: ["src/Billing/**"])] };
        var scope = new ContextScope(Settings: null, [repo], new ContextCaller(ContextCallerKind.Human, Repo: null, ContextClient.Cli));
        var graph = Graph();
        var version = new MapVersion(1, _api, Commit: null, KeyVersion: 1, DateTimeOffset.UnixEpoch, MapVersionStatus.Current);
        var map = new VisibleMap(new MapSnapshot(version, graph, []), graph);
        var inputs = new PipelineInputs(new FixedMap(map), new FixedSources([]), Concept: concept, Code: code);

        return (await pipeline.Run(new QueryContextRequest(new ContextQuery(text), scope), inputs, TestContext.Current.CancellationToken)).Value;
    }

    private static List<ResultItem> CodeItems(ContextResult result) => [.. result.Sections.Where(s => s.Name == "code").SelectMany(s => s.Items)];

    private static string[] CodeNodes(ContextResult result) => [.. CodeItems(result).Select(i => i.Node ?? string.Empty)];

    [Fact, Trait("Lane", "unit")]
    public async Task A_change_request_with_no_anchor_lists_the_files_whose_symbols_carry_its_words_with_a_why()
    {
        var result = await Ask("change how an event is stored", Index());

        Assert.Empty(result.Anchors);
        var item = Assert.Single(CodeItems(result), i => string.Equals(i.Node, "code:" + Catalog, StringComparison.Ordinal));
        Assert.Contains("symbol EventCatalog matches 'event'", item.Why, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_file_that_matches_two_words_ranks_above_one_that_matches_one()
    {
        var result = await Ask("a ledger event", Index());

        var nodes = CodeNodes(result);
        Assert.Contains("code:" + Catalog, nodes, StringComparer.Ordinal);
        Assert.Contains("code:" + LedgerEvent, nodes, StringComparer.Ordinal);
        Assert.True(Array.IndexOf(nodes, "code:" + LedgerEvent) < Array.IndexOf(nodes, "code:" + Catalog), "LedgerEvent.cs matches 'ledger' and 'event'; EventCatalog.cs matches 'event' only");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Graph_code_stays_first_and_a_file_both_find_is_listed_once()
    {
        var result = await Ask("add a new ledger event", Index());

        var nodes = CodeNodes(result);
        Assert.Equal("code:" + LedgerWriter, nodes[0]);
        _ = Assert.Single(nodes, n => string.Equals(n, "code:" + LedgerWriter, StringComparison.Ordinal));
        Assert.Contains("code:" + LedgerEvent, nodes, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Change_verbs_do_not_pick_files()
    {
        var result = await Ask("add a new event", Index());

        var nodes = CodeNodes(result);
        Assert.Contains("code:" + Catalog, nodes, StringComparer.Ordinal);
        Assert.DoesNotContain("code:" + AddHandler, nodes, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_query_under_a_pin_skips_the_leg()
    {
        var unpinned = await Ask("report on billing", Index());
        var pinned = await Ask("report on billing", Index(), concept: "billing");

        Assert.Contains("code:" + Billing, CodeNodes(unpinned), StringComparer.Ordinal);
        Assert.DoesNotContain("code:" + Billing, CodeNodes(pinned), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task With_no_index_the_answer_is_what_it_was_without_the_leg()
    {
        var without = await Ask("add a new ledger event", code: null);
        var missing = await Ask("add a new ledger event", Index(CodeIndexState.Missing));
        var unknownRepo = await Ask("add a new ledger event", new FakeCodeSymbolSource([]));

        Assert.Equal(["code:" + LedgerWriter], CodeNodes(without));
        Assert.Equal(CodeNodes(without), CodeNodes(missing));
        Assert.Equal(CodeNodes(without), CodeNodes(unknownRepo));
        Assert.Empty(missing.Degraded);
    }
}
