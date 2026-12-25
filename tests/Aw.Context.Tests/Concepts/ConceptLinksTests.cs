using System.Globalization;
using Aw.Context.Core.Concepts;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;

namespace Aw.Context.Tests.Concepts;

/// <summary>Issue 6744: the links between concepts are far the largest part of the concepts answer, so a question without them must not build them.</summary>
[Trait("Lane", "unit")]
public sealed class ConceptLinksTests
{
    private const int Half = 500;

    private static ConceptsQuery Every => new(MapRead.Current, new ConceptPage(Limit: 2 * Half));

    [Fact]
    public void A_question_without_links_answers_the_same_concepts_and_no_link()
    {
        var graph = ConceptGraph.Product().Build();
        var query = new ConceptsQuery(MapRead.Current, new ConceptPage());

        var all = ConceptBuilder.Build(ConceptGraph.Basis, query, graph, ConceptGraph.Text).Value;
        var bare = ConceptBuilder.Build(ConceptGraph.Basis, query with { Links = false }, graph, ConceptGraph.Text).Value;

        Assert.NotEmpty(all.Links);
        Assert.Empty(bare.Links);
        Assert.Equal(all.Concepts.Select(c => (c.Id.Value, c.Name, c.Size)), bare.Concepts.Select(c => (c.Id.Value, c.Name, c.Size)));
        Assert.Equal((all.Other, all.Next), (bare.Other, bare.Next));
    }

    // Not just dropped from the answer: one edge between two widely shared features makes a quarter of a million links, and building them shows in what the thread allocates.
    [Fact]
    public void A_question_without_links_never_builds_them()
    {
        var graph = TwoHubs();
        _ = Allocated(graph, Every);   // the first run also pays for what is set up once

        var all = Allocated(graph, Every);
        var bare = Allocated(graph, Every with { Links = false });

        Assert.True(all - bare > 10_000_000, string.Create(CultureInfo.InvariantCulture, $"with links {all} bytes, without {bare} bytes"));
    }

    private static long Allocated(GraphSnapshot graph, ConceptsQuery query)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var built = ConceptBuilder.Build(ConceptGraph.Basis, query, graph, ConceptGraph.Text);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(built.IsSuccess);
        return allocated;
    }

    // Each hub belongs to half of the concepts, so the one edge between them links every concept of one half to every concept of the other.
    private static GraphSnapshot TwoHubs()
    {
        var graph = new ConceptGraph().Node("feature:left").Node("feature:right").Edge("feature:left", EdgeType.DependsOn, "feature:right");
        for (var i = 0; i < 2 * Half; i++)
        {
            var id = i.ToString("D4", CultureInfo.InvariantCulture);
            _ = graph.Concept("concept:" + id, "Concept " + id).Member(i < Half ? "feature:left" : "feature:right", "concept:" + id);
        }

        return graph.Build();
    }
}
