using System.Globalization;
using Aw.Context.Core.Graph;
using Aw.Context.Core.WholeMap;
using Aw.Context.Tests.Concepts;

namespace Aw.Context.Tests.WholeMap;

/// <summary>An opened concept's Pages tab (#4643): the answer to tab=pages holds only the pages, their actions and the nodes the section's rows read, so its size follows the pages and not the concept's code.</summary>
public sealed class WholeMapConceptPagesTests
{
    private static readonly WholeMapBasis _basis = new("v7", MapCommit: null, Draft: false, DateTimeOffset.UnixEpoch, Repo: null);

    private static WholeMapView Read(ConceptGraph world, string? tab)
    {
        var graph = world.Build();
        var ask = new WholeMapAsk(_basis, WholeMapDetail.Auto, [], Area: null) { Concept = "concept:big", ConceptTab = tab };
        return WholeMapBuilder.Build(ask, graph, MapAreas.Assign(graph), WholeMapRules.Default, ConceptGraph.Text).Value;
    }

    // The concept: 120 features each with its own code file (240 unrelated code nodes), plus pages with actions, a code file behind an action,
    // an action that also expresses another concept, and a decision that decides an action: everything the section's rows read.
    private static ConceptGraph Big()
    {
        var world = new ConceptGraph().Concept("concept:big", "Big", "Lots.", "derived").Concept("concept:other", "Other", "Else.", "derived");
        for (var i = 0; i < 120; i++)
        {
            var feature = string.Create(CultureInfo.InvariantCulture, $"feature:f{i:000}");
            var code = string.Create(CultureInfo.InvariantCulture, $"code:src/F{i:000}.cs");
            _ = world.Node(feature, string.Create(CultureInfo.InvariantCulture, $"Feature {i:000}")).Node(code).Member(feature, "concept:big").Edge(code, EdgeType.Implements, feature);
        }

        return world
            .Node("surface:screen/availability", "Availability").Node("action:save", "Save availability")
            .Edge("action:save", EdgeType.On, "surface:screen/availability").Edge("action:save", EdgeType.Expresses, "concept:big").Edge("action:save", EdgeType.Expresses, "concept:other")
            .Node("code:src/Save.cs").Edge("code:src/Save.cs", EdgeType.Implements, "action:save")
            .Node("surface:screen/week", "Schedule week").Node("action:submit", "Submit schedule")
            .Edge("action:submit", EdgeType.On, "surface:screen/week").Edge("action:submit", EdgeType.Expresses, "concept:big")
            .Node("decision:why-submit", "Why submit").Edge("decision:why-submit", EdgeType.Decides, "action:submit");
    }

    private static string Shape(WholeMapView view)
    {
        var kinds = (view.Nodes ?? []).GroupBy(n => n.Kind).OrderBy(g => g.Key.ToString(), StringComparer.Ordinal).Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Key}={g.Count()}"));
        return string.Create(CultureInfo.InvariantCulture, $"{view.Nodes?.Count ?? 0} nodes ({string.Join(", ", kinds)}), {view.Edges?.Count ?? 0} edges, {view.Areas.Count} areas, {view.AreaEdges.Count} area edges, concept list {(view.ConceptList is null ? "null" : "set")}");
    }

    // What the section's rows read from an answer, as text: each page, its actions, and per action the code, the other concepts it expresses and the decisions on it.
    private static List<string> Rows(WholeMapView view)
    {
        var nodes = (view.Nodes ?? []).ToDictionary(static n => n.Key.Value, static n => n, StringComparer.Ordinal);
        var edges = view.Edges ?? [];
        return [.. (view.Pages ?? []).Where(nodes.ContainsKey).Select(page => Page(page, nodes, edges))];
    }

    private static string Page(string page, IReadOnlyDictionary<string, WholeMapNode> nodes, IReadOnlyList<WholeMapEdge> edges)
    {
        var code = edges.Any(e => e.Type == EdgeType.Implements && e.To.Value == page);
        var actions = edges.Where(e => e.Type == EdgeType.On && e.To.Value == page && IsAction(nodes, e.From.Value)).Select(static e => e.From.Value).Order(StringComparer.Ordinal).Select(a => Action(a, nodes, edges));
        return $"{page} pageCode={code} [{string.Join("; ", actions)}]";
    }

    private static bool IsAction(IReadOnlyDictionary<string, WholeMapNode> nodes, string key) => nodes.TryGetValue(key, out var n) && n.Kind == NodeKind.Action;

    private static string Action(string key, IReadOnlyDictionary<string, WholeMapNode> nodes, IReadOnlyList<WholeMapEdge> edges)
    {
        var code = edges.Where(e => e.Type == EdgeType.Implements && e.To.Value == key).Select(static e => e.From.Value).Order(StringComparer.Ordinal);
        var also = edges.Where(e => e.Type == EdgeType.Expresses && e.From.Value == key && e.To.Value != "concept:big" && nodes.ContainsKey(e.To.Value)).Select(static e => e.To.Value).Order(StringComparer.Ordinal);
        var decisions = edges.Count(e => e.Type == EdgeType.Decides && e.To.Value == key);
        return string.Create(CultureInfo.InvariantCulture, $"{key} code={string.Join('+', code)} also={string.Join('+', also)} decisions={decisions}");
    }

    [Fact, Trait("Lane", "unit")]
    public void The_pages_tab_answers_only_pages_their_actions_and_the_nodes_their_rows_read()
    {
        var view = Read(Big(), "pages");

        var keys = (view.Nodes ?? []).Select(static n => n.Key.Value).ToList();
        var shape = Shape(view);
        var unrelated = keys.Where(static k => k.StartsWith("feature:", StringComparison.Ordinal) || k.StartsWith("code:src/F", StringComparison.Ordinal)).ToList();
        Assert.True(unrelated.Count == 0, $"the pages tab answered {unrelated.Count} members and unrelated code files; the whole answer was {shape}");
        Assert.True(keys.Count <= 12, $"the answer's size follows the concept, not its pages: {shape}");
        foreach (var needed in new[] { "surface:screen/availability", "surface:screen/week", "action:save", "action:submit", "code:src/Save.cs", "concept:other", "decision:why-submit" })
        {
            Assert.True(keys.Contains(needed, StringComparer.Ordinal), $"the pages tab answer lacks {needed} the section's rows read; it holds {shape}");
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void The_pages_tab_answer_has_no_areas_and_no_member_list()
    {
        var view = Read(Big(), "pages");

        Assert.True(view.Areas.Count == 0 && view.AreaEdges.Count == 0 && view.ConceptList is null, $"the pages tab answer still carries the concept's map and list: {Shape(view)}");
    }

    [Fact, Trait("Lane", "unit")]
    public void The_pages_tab_answer_gives_the_same_page_rows_as_the_uncut_answer()
    {
        var uncut = Read(Big(), tab: null);
        var cut = Read(Big(), "pages");

        Assert.Equal(uncut.Pages, cut.Pages);
        Assert.True(Rows(uncut).Count > 0, "the uncut answer holds no page rows, so the comparison proves nothing");
        Assert.True(Rows(uncut).SequenceEqual(Rows(cut), StringComparer.Ordinal),
            $"the page rows differ.\nuncut: {string.Join(" | ", Rows(uncut))}\npages: {string.Join(" | ", Rows(cut))}\npages answer was {Shape(cut)}");
    }
}
