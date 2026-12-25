using System.Text.Json;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Code;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Extract;
using Aw.Context.Tests.Map;

namespace Aw.Context.Tests.BuildMap;

/// <summary>#4842: the map build leaves out a node whose key the scrubber would redact or block, with its edges, and counts it; the key text is reported nowhere.</summary>
[Trait("Lane", "unit")]
public sealed class BuildMapSecretKeyTests : IDisposable
{
    private const string SecretPath = "src/" + FakeScrubber.Secret + "/commands.ts";
    private const string BlockedPath = "src/" + FakeScrubber.BlockMe + "/commands.ts";
    private const string Registers = "register({ id: \"close-pane\", title: \"Close pane\" });";
    private static readonly NodeKey _secretNode = NodeKey.From("code:" + SecretPath);
    private static readonly NodeKey _blockedNode = NodeKey.From("code:" + BlockedPath);
    private readonly List<MapWorld> _worlds = [];

    public void Dispose()
    {
        foreach (var world in _worlds)
        {
            world.Dispose();
        }
    }

    [Fact]
    public async Task A_code_path_the_scrubber_redacts_is_not_saved_in_the_draft()
    {
        var (_, draft) = await Build(SecretPath);

        Assert.Null(draft.Graph.Nodes.FirstOrDefault(n => n.Key.Value == _secretNode.Value));
        Assert.DoesNotContain(draft.Graph.Nodes, n => n.Key.Value.Contains(FakeScrubber.Secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_edges_at_a_dropped_node_are_gone_too_so_every_edge_end_still_exists()
    {
        var (_, draft) = await Build(SecretPath);

        Assert.DoesNotContain(draft.Graph.Edges, e => e.From.Value == _secretNode.Value || e.To.Value == _secretNode.Value);
        var keys = draft.Graph.Nodes.Select(n => n.Key.Value).ToHashSet(StringComparer.Ordinal);
        Assert.All(draft.Graph.Edges, e => Assert.True(keys.Contains(e.From.Value) && keys.Contains(e.To.Value), $"{e.Type} edge has an end that is not a node"));
    }

    [Fact]
    public async Task Nothing_in_the_saved_draft_holds_the_secret_path()
    {
        var (_, draft) = await Build(SecretPath);

        Assert.DoesNotContain(FakeScrubber.Secret, Text(draft), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_report_counts_the_withheld_values_and_never_holds_their_text()
    {
        var (report, _) = await Build(SecretPath);

        Assert.Equal(2, report.SecretKeysDropped);   // the code node's key and the file's evidence key
        var everything = string.Join('\n', report.Degraded.Concat(report.Notes).Append(report.ToString()));
        Assert.DoesNotContain(FakeScrubber.Secret, everything, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_key_the_scrubber_blocks_is_dropped_too()
    {
        var (report, draft) = await Build(BlockedPath);

        Assert.Equal(2, report.SecretKeysDropped);
        Assert.Null(draft.Graph.Nodes.FirstOrDefault(n => n.Key.Value == _blockedNode.Value));
        Assert.DoesNotContain(draft.Graph.Edges, e => e.From.Value == _blockedNode.Value || e.To.Value == _blockedNode.Value);
    }

    [Fact]
    public async Task A_clean_build_reports_zero_and_keeps_its_code_nodes()
    {
        var (report, draft) = await Build("src/commands/more.ts");

        Assert.Equal(0, report.SecretKeysDropped);
        Assert.Contains(draft.Graph.Nodes, n => n.Key.Value == "code:src/commands/more.ts");
    }

    [Fact]
    public async Task A_title_read_from_the_sources_that_holds_a_secret_is_not_saved_in_the_draft()
    {
        var (report, draft) = await Build("src/commands/more.ts", $$"""register({ id: "more-pane", title: "{{FakeScrubber.Secret}}" });""");

        Assert.DoesNotContain(FakeScrubber.Secret, Text(draft), StringComparison.Ordinal);
        Assert.True(report.SecretKeysDropped > 0, "nothing was counted");
    }

    // why: every field of a node and an edge that no answer cleans, one at a time, on a map the build carries over; a new field is caught by ImportMapSecretFieldTests' property list
    [Theory]
    [InlineData("node.key", false)]
    [InlineData("node.attributes", false)]
    [InlineData("node.evidence.record", true)]
    [InlineData("node.evidence.span", true)]
    [InlineData("edge.from", false)]
    [InlineData("edge.to", false)]
    [InlineData("edge.evidence.record", true)]
    [InlineData("edge.evidence.span", true)]
    public async Task A_secret_in_one_field_of_the_current_map_is_not_in_the_draft(string place, bool nodeStays)
    {
        var world = World(MapWorld.BuildFiles);
        var current = Maps.Checked(Maps.Fixture());
        var planted = Maps.Key("code:src/planted.ts");
        var secret = Maps.Key($"code:src/{FakeScrubber.Secret}.ts");
        var node = Node(place, place == "node.key" ? secret : planted);
        var edge = Edge(place, planted, current.Graph.Nodes[0].Key, secret);
        IReadOnlyList<GraphNode> added = string.Equals(place, "edge.from", StringComparison.Ordinal) || string.Equals(place, "edge.to", StringComparison.Ordinal) ? [node, new GraphNode(secret, "Planted")] : [node];
        var graph = current.Graph with { Nodes = [.. current.Graph.Nodes, .. added], Edges = [.. current.Graph.Edges, edge] };
        _ = (await world.Store.SaveCurrent(current with { Graph = graph }, DateTimeOffset.UnixEpoch, MapWorld.None)).Value;

        _ = (await world.Map.BuildMap(progress: null, MapWorld.HumanWith(MapWorld.OnlyFixtureRepo), MapWorld.None)).Value;
        var draft = (await world.Store.Snapshot(draft: true, MapWorld.None)).Value!;

        Assert.DoesNotContain(FakeScrubber.Secret, Text(draft), StringComparison.Ordinal);
        Assert.True(!nodeStays || draft.Graph.Nodes.Any(n => n.Key.Value == planted.Value), "the node with a clean key was dropped with its evidence");
    }

    [Fact]
    public async Task A_node_of_the_current_map_stays_and_loses_attributes_that_name_a_secret()
    {
        var world = World(MapWorld.BuildFiles);
        var current = Maps.Checked(Maps.Fixture());
        var planted = new GraphNode(Maps.Key("code:src/planted.ts"), "Planted", Attributes: JsonSerializer.SerializeToElement(new Dictionary<string, string>(StringComparer.Ordinal) { ["password"] = "made-up-value" }));
        var graph = current.Graph with { Nodes = [.. current.Graph.Nodes, planted] };
        _ = (await world.Store.SaveCurrent(current with { Graph = graph }, DateTimeOffset.UnixEpoch, MapWorld.None)).Value;

        var report = (await world.Map.BuildMap(progress: null, MapWorld.HumanWith(MapWorld.OnlyFixtureRepo), MapWorld.None)).Value;
        var draft = (await world.Store.Snapshot(draft: true, MapWorld.None)).Value!;

        Assert.DoesNotContain("made-up-value", Text(draft), StringComparison.Ordinal);
        Assert.Contains(draft.Graph.Nodes, n => n.Key.Value == planted.Key.Value);
        Assert.True(report.SecretKeysDropped > 0, "nothing was counted");
    }

    private static GraphNode Node(string place, NodeKey key) => new(
        key,
        "Planted",
        Evidence: Evidence(place, "node.evidence"),
        Attributes: place == "node.attributes" ? JsonSerializer.SerializeToElement(new[] { FakeScrubber.Secret }) : null);

    private static GraphEdge Edge(string place, NodeKey from, NodeKey to, NodeKey secret) =>
        new(place == "edge.from" ? secret : from, place == "edge.to" ? secret : to, EdgeType.Reads, Evidence: Evidence(place, "edge.evidence"));

    private static IReadOnlyList<EvidenceRef>? Evidence(string place, string of) =>
        place == of + ".record" ? [new EvidenceRef(RecordKey.From($"repo:aw-split-panes/src/{FakeScrubber.Secret}.ts"))]
        : place == of + ".span" ? [new EvidenceRef(RecordKey.From("linear:issue/PLANTED-1"), FakeScrubber.Secret)]
        : null;

    private static string Text(MapSnapshot draft) => JsonSerializer.Serialize(draft.Graph) + JsonSerializer.Serialize(draft.Overrides);

    private MapWorld World(IReadOnlyDictionary<string, string> files)
    {
        var world = new MapWorld(new FakeRepoReader(MapWorld.Repos[0], MapWorld.Head, files), codeSearch: new FakeCodeSearch(MapWorld.Repos[0], MapWorld.Head, files));
        _worlds.Add(world);
        return world;
    }

    private async Task<(MapBuildReport Report, MapSnapshot Draft)> Build(string extraPath, string content = Registers)
    {
        var files = new Dictionary<string, string>(MapWorld.BuildFiles, StringComparer.Ordinal) { [extraPath] = content };
        var world = World(files);
        var report = (await world.Map.BuildMap(progress: null, MapWorld.HumanWith(MapWorld.OnlyFixtureRepo), MapWorld.None)).Value;
        var draft = (await world.Store.Snapshot(draft: true, MapWorld.None)).Value!;
        return (report, draft);
    }
}
