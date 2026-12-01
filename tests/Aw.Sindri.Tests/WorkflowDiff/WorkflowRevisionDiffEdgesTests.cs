using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Diff;
using static Aw.Sindri.Tests.WorkflowDiff.DiffFixtures;

namespace Aw.Sindri.Tests.WorkflowDiff;

/// <summary>The edges a revision adds and removes (#2977).</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowRevisionDiffEdgesTests
{
    [Fact]
    public void An_edge_only_the_newer_revision_has_is_added()
    {
        var older = Spec([Node("a"), Node("b")]);
        var newer = Spec([Node("a"), Node("b")], Edge("a", "b"));

        var diff = WorkflowRevisionDiff.Between(older, newer, Catalog);

        Assert.Equal(Edge("a", "b"), Assert.Single(diff.EdgesAdded));
        Assert.Empty(diff.EdgesRemoved);
    }

    [Fact]
    public void An_edge_only_the_older_revision_has_is_removed()
    {
        var older = Spec([Node("a"), Node("b")], Edge("a", "b"));
        var newer = Spec([Node("a"), Node("b")]);

        var diff = WorkflowRevisionDiff.Between(older, newer, Catalog);

        Assert.Equal(Edge("a", "b"), Assert.Single(diff.EdgesRemoved));
        Assert.Empty(diff.EdgesAdded);
    }

    [Fact]
    public void Moving_an_edge_to_another_output_removes_the_old_edge_and_adds_the_new_one()
    {
        var older = Spec([Node("a"), Node("b")], Edge("a", "b", "true"));
        var newer = Spec([Node("a"), Node("b")], Edge("a", "b", "false"));

        var diff = WorkflowRevisionDiff.Between(older, newer, Catalog);

        Assert.Equal(Edge("a", "b", "true"), Assert.Single(diff.EdgesRemoved));
        Assert.Equal(Edge("a", "b", "false"), Assert.Single(diff.EdgesAdded));
    }

    [Fact]
    public void An_edge_both_revisions_have_is_not_listed_even_when_the_edges_come_in_another_order()
    {
        var older = Spec([Node("a"), Node("b"), Node("c")], Edge("a", "b"), Edge("b", "c"));
        var newer = Spec([Node("a"), Node("b"), Node("c")], Edge("b", "c"), Edge("a", "b"));

        var diff = WorkflowRevisionDiff.Between(older, newer, Catalog);

        Assert.Empty(diff.EdgesAdded);
        Assert.Empty(diff.EdgesRemoved);
    }
}
