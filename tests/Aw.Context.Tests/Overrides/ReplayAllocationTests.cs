using System.Globalization;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Overrides;
using Aw.Context.Core.Results;

namespace Aw.Context.Tests.Overrides;

/// <summary>A view build replays every override (#5929: 278k of them), so what one row costs is bounded, and the ids it is hashed to stay the stored ones.</summary>
public sealed class ReplayAllocationTests
{
    private const int Links = 2000;
    private const long BytesPerOverride = 1200;

    private static readonly DateTimeOffset _at = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    [Fact, Trait("Lane", "unit")]
    public void Replaying_accepts_allocates_little_per_override()
    {
        var (graph, overrides) = AcceptedLinksAndNodes();
        _ = OverrideApplier.Apply(graph, overrides);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var applied = OverrideApplier.Apply(graph, overrides);
        var each = (GC.GetAllocatedBytesForCurrentThread() - before) / overrides.Count;

        Assert.All(applied.Graph.Edges, e => Assert.Equal(Provenance.Human, e.Provenance));
        Assert.Empty(applied.Orphaned);
        Assert.InRange(each, 1, BytesPerOverride);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_override_keeps_the_id_it_was_stored_under()
    {
        var tabs = NodeKey.From("feature:tabs");
        MapOverride[] rows =
        [
            new(OverrideAction.Accept, tabs, "avery", _at),
            new(OverrideAction.Rename, tabs, "avery", _at, "Régles 𝄞"),
            new(OverrideAction.Accept, NodeKey.From("code:src/a.ts"), "avery", _at, Link: LinkId.From("edge:0123456789abcdef")),
            new(OverrideAction.Undo, tabs, "avery", _at, Undoes: OverrideId.From("ovr_0123456789abcdef")),
            new(OverrideAction.Merge, tabs, "avery", _at, new string('é', 700), NodeKey.From("feature:other"), "abc"),
        ];

        Assert.Equal(
            ["ovr_c4d52a7d3ca8e844", "ovr_a919c17ccc38d9d4", "ovr_0ddc15ea34eb93ee", "ovr_2282c291ed084dc6", "ovr_3cc4561f6f004a5d"],
            rows.Select(r => r.ToId().Value),
            StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_link_keeps_its_id() =>
        Assert.Equal("edge:5b0567c54e9d34d3", LinkIds.For(new GraphEdge(NodeKey.From("code:src/a.ts"), NodeKey.From("feature:tabs"), EdgeType.Implements)).Value);

    // Every link accepted, then every file node: the two kinds a build's engine accepts write in bulk, all at one moment.
    private static (GraphSnapshot Graph, IReadOnlyList<MapOverride> Overrides) AcceptedLinksAndNodes()
    {
        var feature = new GraphNode(NodeKey.From("feature:tabs"), "Tabs", Provenance.Model);
        var files = Enumerable.Range(0, Links)
            .Select(i => new GraphNode(NodeKey.From("code:src/tabs/groups/File" + i.ToString("d5", CultureInfo.InvariantCulture) + ".ts"), "File", Provenance.Model))
            .ToList();
        var edges = files.Select(f => new GraphEdge(f.Key, feature.Key, EdgeType.Implements, Provenance.Model)).ToList();
        var graph = GraphSnapshot.Empty with { Nodes = [feature, .. files], Edges = edges };
        var overrides = edges.Select(e => new MapOverride(OverrideAction.Accept, e.From, MapOverride.EngineWho, _at, Link: LinkIds.For(e)))
            .Concat(files.Select(f => new MapOverride(OverrideAction.Accept, f.Key, MapOverride.EngineWho, _at)))
            .ToList();
        return (graph, overrides);
    }
}
