using System.Globalization;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Core.Results;
using Aw.Context.Core.Sources;
using Aw.Context.Infrastructure.Graph;
using Aw.Context.Infrastructure.Store;
using Aw.Context.Testing.Map;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.Map;

/// <summary>A serve holds its map and reloads it after a write (#5852), so a loaded graph repeats no key and a row costs little to read.</summary>
public sealed class GraphReadAllocationTests
{
    private const int Files = 5000;
    private const int EdgesPerFile = 4;
    private const long BytesPerRow = 650;

    [Fact, Trait("Lane", "integration")]
    public async Task A_loaded_graph_holds_each_key_once_and_allocates_little_per_row()
    {
        using var home = new TempHome();
        var settings = SettingsFromEnvironment.Read(home.Environment);
        using var database = new ContextDatabase(settings, new FakeTimeProvider());
        var store = new SqliteGraphStore(database, settings);
        var map = Large();
        var version = (await store.SaveCurrent(new MapImport(ContextRepoName.From(FixtureMap.Repo), "abc", map, []), DateTimeOffset.UnixEpoch, MapWorld.None)).Value.Number;
        _ = await store.Read(version, MapWorld.None);
        var rows = map.Nodes.Count + (2 * map.Edges.Count);   // a node row, an edge row and the edge's evidence row

        var held = GC.GetTotalMemory(forceFullCollection: true);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var read = (await store.Read(version, MapWorld.None)).Value;
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        var retained = GC.GetTotalMemory(forceFullCollection: true) - held;

        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture, $"graph load: rows={rows} allocated={allocated} retained={retained} bytesPerRow={allocated / rows}"));
        Assert.Equal(map.Edges.Count, read.Edges.Count);
        var keys = read.Nodes.ToDictionary(n => n.Key.Value, n => n.Key.Value, StringComparer.Ordinal);
        Assert.All(read.Edges, e => Assert.True(ReferenceEquals(keys[e.From.Value], e.From.Value) && ReferenceEquals(keys[e.To.Value], e.To.Value)));
        Assert.Same(read.Edges[0].EvidenceOrEmpty[0].Key.Value, read.Edges[1].EvidenceOrEmpty[0].Key.Value);
        Assert.InRange(allocated / rows, 1, BytesPerRow);
    }

    // Every file implements a few features and cites itself as the evidence.
    private static GraphSnapshot Large()
    {
        var features = Enumerable.Range(0, EdgesPerFile)
            .Select(i => new GraphNode(NodeKey.From("feature:area-" + i.ToString(CultureInfo.InvariantCulture)), "Area", Provenance.Model))
            .ToList();
        var files = Enumerable.Range(0, Files).Select(i => "src/tabs/groups/File" + i.ToString("d5", CultureInfo.InvariantCulture) + ".ts").ToList();
        var nodes = files.Select(f => new GraphNode(NodeKey.From("code:" + f), "File", Provenance.Model)).ToList();
        var edges = files.SelectMany(f => features.Select(x => new GraphEdge(NodeKey.From("code:" + f), x.Key, EdgeType.Implements, Provenance.Model,
            Evidence: [new EvidenceRef(RecordKey.From("repo:aw-split-panes/" + f), "1-20")]))).ToList();
        return new GraphSnapshot([.. features, .. nodes], edges, [], []);
    }
}
