using System.Diagnostics;
using System.Globalization;
using Aw.Context.Core.Graph;
using Aw.Context.Core.WholeMap;
using Aw.Context.Tests.Concepts;

namespace Aw.Context.Tests.WholeMap;

/// <summary>
/// The whole-map build stays near-linear up to the size #4363 reported (52,000 nodes, about 342,000 edges, no concept). The test compares that build with one of a
/// graph a quarter the size, in the same run: a slow or busy computer slows both, while a new per-node full pass over the nodes or edges makes the ratio grow
/// towards 16. It sets no limit in seconds. Heavy lane: it builds a big graph.
/// </summary>
public sealed class WholeMapBuildScaleTests
{
    private const int Features = 12_000;
    private const int Records = 4_000;
    private const int Routes = 2_000;
    private const int Screens = 1_000;
    private const int CodeFiles = 33_000;
    private const int ComponentRoutes = 1_000;
    private const int DependsOnEdges = 300_000;
    private const int Smaller = 4;
    private const int Rounds = 3;

    // Four times the graph costs about 4 to 6 times the time when the build is linear, and about 16 times when it is quadratic.
    private const double MaxRatio = 10;
    private static readonly WholeMapBasis _basis = new("v1", MapCommit: null, Draft: false, DateTimeOffset.UnixEpoch, Repo: null);

    private static string Id(string prefix, int i) => prefix + i.ToString(CultureInfo.InvariantCulture);

    private static GraphNode Node(string key) => new(NodeKey.From(key), key);

    private static GraphEdge Edge(string from, string to, EdgeType type) => new(NodeKey.From(from), NodeKey.From(to), type);

    // Deterministic: a fixed seed, the same graph every run.
    private static GraphSnapshot Generate(int divisor)
    {
        var (features, codeFiles, componentRoutes, dependsOnEdges) = (Features / divisor, CodeFiles / divisor, ComponentRoutes / divisor, DependsOnEdges / divisor);
        var random = new Random(4363);
        var nodes = new List<GraphNode>((Features + Records + Routes + Screens + CodeFiles) / divisor);
        var edges = new List<GraphEdge>((DependsOnEdges + (2 * Features) + Routes + Screens) / divisor);
        var code = new string[codeFiles];
        for (var i = 0; i < codeFiles; i++)
        {
            // The first componentRoutes files are components a route is implemented from; the rest alternate between .cs and .ts.
            code[i] = i < componentRoutes ? $"code:web/pages/{Id("P", i)}.tsx" : $"code:src/{Id("f", i)}{(i % 2 == 0 ? ".cs" : ".ts")}";
            nodes.Add(Node(code[i]));
        }

        for (var i = 0; i < features; i++)
        {
            var feature = "feature:" + Id("f", i);
            nodes.Add(Node(feature));
            edges.Add(Edge(code[random.Next(codeFiles)], feature, EdgeType.Implements));
            edges.Add(Edge(code[random.Next(codeFiles)], feature, EdgeType.Implements));
        }

        AddProductNodes(nodes, edges, code, random, divisor);

        for (var i = 0; i < dependsOnEdges; i++)
        {
            edges.Add(Edge(code[random.Next(codeFiles)], code[random.Next(codeFiles)], EdgeType.DependsOn));
        }

        return new GraphSnapshot(nodes, edges, [], []);
    }

    private static void AddProductNodes(List<GraphNode> nodes, List<GraphEdge> edges, string[] code, Random random, int divisor)
    {
        var componentRoutes = ComponentRoutes / divisor;
        for (var i = 0; i < Records / divisor; i++)
        {
            nodes.Add(Node("record:" + Id("r", i)));
        }

        for (var i = 0; i < Routes / divisor; i++)
        {
            var route = $"surface:route/GET:/{Id("r", i)}";
            nodes.Add(Node(route));
            edges.Add(Edge(code[i < componentRoutes ? i : random.Next(componentRoutes, code.Length)], route, EdgeType.Implements));
        }

        for (var i = 0; i < Screens / divisor; i++)
        {
            var screen = $"surface:screen/{Id("s", i)}";
            nodes.Add(Node(screen));
            edges.Add(Edge(code[random.Next(code.Length)], screen, EdgeType.Implements));
        }
    }

    [Fact, Trait("Lane", "heavy")]
    public void The_whole_map_build_grows_near_linearly_up_to_the_reported_size()
    {
        var output = TestContext.Current.TestOutputHelper;
        var small = Generate(Smaller);
        var large = Generate(1);
        output?.WriteLine(string.Create(CultureInfo.InvariantCulture, $"graphs: {small.Nodes.Count} and {large.Nodes.Count} nodes, {small.Edges.Count} and {large.Edges.Count} edges"));

        // One unmeasured build compiles the code. Then the sizes take turns, and the fastest run of each counts: a burst of other work doesn't decide the ratio.
        _ = BuildAll(small, output);
        var smallest = TimeSpan.MaxValue;
        var largest = TimeSpan.MaxValue;
        for (var round = 0; round < Rounds; round++)
        {
            smallest = TimeSpan.FromTicks(Math.Min(smallest.Ticks, BuildAll(small, output).Ticks));
            largest = TimeSpan.FromTicks(Math.Min(largest.Ticks, BuildAll(large, output).Ticks));
        }

        var ratio = largest / smallest;
        Assert.True(ratio < MaxRatio, string.Create(CultureInfo.InvariantCulture, $"the whole-map build of {large.Nodes.Count} nodes took {ratio:0.0} times as long as that of {small.Nodes.Count} nodes ({largest.TotalSeconds:0.00} s and {smallest.TotalSeconds:0.00} s; limit {MaxRatio:0}, #4363)"));
    }

    private static TimeSpan BuildAll(GraphSnapshot graph, ITestOutputHelper? output)
    {
        var total = Stopwatch.StartNew();
        var rules = WholeMapRules.Default;

        var stage = Stopwatch.StartNew();
        var areas = MapAreas.Assign(graph, rules.AreaCap);
        Report(output, "MapAreas.Assign", stage);

        // The desktop's open reads the overview first, then each opened part: the pages in no concept, the 'other' concept and the first area's nodes.
        var overview = Build(new WholeMapAsk(_basis, WholeMapDetail.Auto, []), graph, areas, output, "Build auto (overview)");
        _ = Build(new WholeMapAsk(_basis, WholeMapDetail.Auto, []) { PagesInNoConcept = true }, graph, areas, output, "Build pages in no concept");
        _ = Build(new WholeMapAsk(_basis, WholeMapDetail.Auto, []) { Concept = ConceptKeys.Other }, graph, areas, output, "Build concept:other");
        if (overview.Areas.Count > 0)
        {
            _ = Build(new WholeMapAsk(_basis, WholeMapDetail.Nodes, [], overview.Areas[0].Key), graph, areas, output, "Build first area (nodes)");
        }

        Report(output, "total", total);
        return total.Elapsed;
    }

    private static WholeMapView Build(WholeMapAsk ask, GraphSnapshot graph, AreaIndex areas, ITestOutputHelper? output, string name)
    {
        var stage = Stopwatch.StartNew();
        var built = WholeMapBuilder.Build(ask, graph, areas, WholeMapRules.Default, ConceptGraph.Text);
        Report(output, name, stage);
        Assert.True(built.IsSuccess, name + " failed");
        return built.Value;
    }

    private static void Report(ITestOutputHelper? output, string name, Stopwatch stage) =>
        output?.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}: {stage.Elapsed.TotalSeconds:0.00} s"));
}
