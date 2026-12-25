using System.Diagnostics;
using System.Globalization;
using Aw.Context.Core.Concepts;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;

namespace Aw.Context.Tests.Concepts;

/// <summary>Issue 6744: how long every page of a large made-up map takes to build, with and without the links between concepts. It reports the times and asserts none.</summary>
public sealed class ConceptLinksScaleTests
{
    private const int Concepts = 1_500;
    private const int Features = 6_000;
    private const int Edges = 12_000;
    private const int PerFeature = 4;

    [Fact, Trait("Lane", "heavy")]
    public void Every_page_of_a_large_map_with_and_without_links()
    {
        var graph = Large();
        _ = Pages(graph, links: false);   // one unmeasured run compiles the code

        var (slow, linked) = Pages(graph, links: true);
        var (fast, unlinked) = Pages(graph, links: false);

        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture, $"every page: {slow.TotalSeconds:0.00} s with {linked} links, {fast.TotalSeconds:0.00} s without"));
        Assert.True(linked > 0);
        Assert.Equal(0, unlinked);
    }

    private static (TimeSpan Took, long Links) Pages(GraphSnapshot graph, bool links)
    {
        var watch = Stopwatch.StartNew();
        long count = 0;
        string? cursor = null;
        do
        {
            var query = new ConceptsQuery(MapRead.Current, new ConceptPage(cursor)) { Links = links };
            var view = ConceptBuilder.Build(ConceptGraph.Basis, query, graph, ConceptGraph.Text).Value;
            count += view.Links.Count;
            cursor = view.Next;
        }
        while (cursor is not null);

        return (watch.Elapsed, count);
    }

    // Features in several concepts each, joined by many edges; fixed seed, so every run builds the same graph.
    private static GraphSnapshot Large()
    {
        var random = new Random(6744);
        var graph = new ConceptGraph();
        for (var i = 0; i < Concepts; i++)
        {
            _ = graph.Concept(Key("concept:", i), Key("Concept ", i));
        }

        for (var i = 0; i < Features; i++)
        {
            _ = graph.Node(Key("feature:", i));
            for (var j = 0; j < PerFeature; j++)
            {
                _ = graph.Member(Key("feature:", i), Key("concept:", random.Next(Concepts)));
            }
        }

        for (var i = 0; i < Edges; i++)
        {
            _ = graph.Edge(Key("feature:", random.Next(Features)), EdgeType.DependsOn, Key("feature:", random.Next(Features)));
        }

        return graph.Build();
    }

    private static string Key(string prefix, int i) => prefix + i.ToString("D5", CultureInfo.InvariantCulture);
}
