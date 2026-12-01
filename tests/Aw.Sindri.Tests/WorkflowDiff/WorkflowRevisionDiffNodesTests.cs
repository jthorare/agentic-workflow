using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Diff;
using static Aw.Sindri.Tests.WorkflowDiff.DiffFixtures;

namespace Aw.Sindri.Tests.WorkflowDiff;

/// <summary>The steps a revision adds and removes (#2977).</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowRevisionDiffNodesTests
{
    [Fact]
    public void A_step_only_the_newer_revision_has_is_added_with_its_kind_in_words_and_its_title()
    {
        var older = Spec([Node("start")]);
        var newer = Spec([Node("start"), Node("tick", "schedule", "Every morning")]);

        var diff = WorkflowRevisionDiff.Between(older, newer, Catalog);

        var added = Assert.Single(diff.NodesAdded);
        Assert.Equal(("tick", "Schedule", "Every morning"), (added.Id.Value, added.Kind, added.Title));
        Assert.Empty(diff.NodesRemoved);
        Assert.Empty(diff.NodesChanged);
    }

    [Fact]
    public void A_step_only_the_older_revision_has_is_removed()
    {
        var older = Spec([Node("start"), Node("old", "mystery", "Old step")]);
        var newer = Spec([Node("start")]);

        var diff = WorkflowRevisionDiff.Between(older, newer, Catalog);

        var removed = Assert.Single(diff.NodesRemoved);
        Assert.Equal(("old", "mystery", "Old step"), (removed.Id.Value, removed.Kind, removed.Title));   // a type no block knows reads as written
        Assert.Empty(diff.NodesAdded);
    }

    [Fact]
    public void Added_steps_come_in_the_newer_revisions_order_and_removed_steps_in_the_older_ones()
    {
        var older = Spec([Node("a"), Node("b"), Node("c")]);
        var newer = Spec([Node("z"), Node("a"), Node("y")]);

        var diff = WorkflowRevisionDiff.Between(older, newer, Catalog);

        Assert.Equal("z,y", string.Join(',', diff.NodesAdded.Select(static n => n.Id.Value)));
        Assert.Equal("b,c", string.Join(',', diff.NodesRemoved.Select(static n => n.Id.Value)));
    }

    // a guard: it holds on the stub too
    [Fact]
    public void Two_identical_graphs_have_no_difference()
    {
        var spec = Spec([Node("start"), Node("tick", "schedule")], Edge("tick", "start"));

        var diff = WorkflowRevisionDiff.Between(spec, spec, Catalog);

        Assert.True(diff.IsEmpty);
    }
}
