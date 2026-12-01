using Aw.Context.Core.Concepts;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Map;

namespace Aw.Context.Tests.Concepts;

/// <summary>#2975: suggested concepts that overlap come back as one row, with the names of what folded into it in Also.</summary>
[Trait("Lane", "unit")]
public sealed class ConceptFoldTests
{
    private static ConceptGraph Tabs() => new ConceptGraph()
        .ConceptWithTerms("concept:tab-a", "Open tab management", "tab", "groups", "group", "strip", "manage")
        .ConceptWithTerms("concept:tab-b", "Tab grouping", "tab", "groups", "group", "collapse", "expand")
        .ConceptWithTerms("concept:tab-c", "Tab grouping and pinning", "tab", "groups", "group", "pin", "restore")
        .ConceptWithTerms("concept:billing", "Billing", "invoice", "refund", "card", "money", "ledger")
        .Node("feature:strip", "Strip").Node("feature:collapse", "Collapse").Node("feature:restore", "Restore").Node("feature:invoices", "Invoices")
        .Node("code:src/Strip.cs").Node("code:src/Collapse.cs").Node("code:src/Restore.cs").Node("code:src/Invoices.cs")
        .Member("feature:strip", "concept:tab-a").Member("feature:collapse", "concept:tab-b").Member("feature:restore", "concept:tab-c").Member("feature:invoices", "concept:billing")
        .Edge("code:src/Strip.cs", EdgeType.Implements, "feature:strip").Edge("code:src/Collapse.cs", EdgeType.Implements, "feature:collapse")
        .Edge("code:src/Restore.cs", EdgeType.Implements, "feature:restore").Edge("code:src/Invoices.cs", EdgeType.Implements, "feature:invoices");

    private static ConceptsView Read(ConceptGraph graph, ConceptPage? page = null, PinSet? pins = null) =>
        ConceptBuilder.Build(ConceptGraph.Basis, new ConceptsQuery(MapRead.Current, page ?? new ConceptPage()), graph.Build(), ConceptGraph.Text, pins).Value;

    [Fact]
    public void The_three_tab_concepts_come_back_as_one_row_that_names_the_other_two()
    {
        var view = Read(Tabs());

        Assert.Equal(["concept:billing", "concept:tab-a"], view.Concepts.Select(c => c.Id.Value), StringComparer.Ordinal);
        Assert.Equal(["Tab grouping", "Tab grouping and pinning"], view.Concepts.Single(c => c.Id.Value == "concept:tab-a").Also, StringComparer.Ordinal);
        Assert.Null(view.Concepts.Single(c => c.Id.Value == "concept:billing").Also);
    }

    [Fact]
    public void The_kept_row_counts_what_its_twins_hold()
    {
        var view = Read(Tabs());

        Assert.Equal(new ConceptSize(3, 0, 0, 3), view.Concepts.Single(c => c.Id.Value == "concept:tab-a").Size);
    }

    [Fact]
    public void A_pinned_concept_never_folds()
    {
        var graph = Tabs();
        var pin = ConceptPin.Of(ConceptId.From("tab-b"), "Tab grouping", "Groups of tabs.", features: null, paths: ["tabs/**"]);
        var repo = new ContextRepo(ContextRepoName.From("web"), "/web") { Concepts = [pin] };

        var view = Read(graph, pins: PinSet.Of([repo], [repo], graph.Build()));

        Assert.Contains("concept:tab-b", view.Concepts.Select(c => c.Id.Value));
        Assert.DoesNotContain("Tab grouping", view.Concepts.Single(c => c.Id.Value == "concept:tab-a").Also ?? []);
    }

    [Fact]
    public void A_twin_that_would_sit_on_the_second_page_still_folds_and_the_pages_shrink()
    {
        var graph = new ConceptGraph()
            .ConceptWithTerms("concept:a", "Aaa tab", "tab", "groups", "group")
            .ConceptWithTerms("concept:z", "Zzz tab", "tab", "groups", "group");

        var view = Read(graph, new ConceptPage(Cursor: null, Limit: 1));

        Assert.Equal(["concept:a"], view.Concepts.Select(c => c.Id.Value), StringComparer.Ordinal);
        Assert.Equal(["Zzz tab"], view.Concepts[0].Also, StringComparer.Ordinal);
        Assert.Null(view.Next);
    }
}
