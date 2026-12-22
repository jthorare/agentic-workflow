using Aw.Kernel.Testing;
using Aw.Sindri.Core.Digests;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Tests.Digests;

/// <summary>Which notes stay quiet (issue 5255): exactly the ones the profile names, one workflow and one notify node each.</summary>
[Lane(TestLane.Unit)]
public sealed class QuietNoticesTests
{
    private static readonly WorkflowRunId _run = WorkflowRunId.From("nightly@3:12");

    [Fact]
    public void Only_the_named_node_of_the_named_workflow_is_quiet()
    {
        string[] quiet = ["nightly/say_done"];

        Assert.True(QuietNotices.Holds(quiet, _run, NodeId.From("say_done")));
        Assert.False(QuietNotices.Holds(quiet, _run, NodeId.From("say_broken")));
        Assert.False(QuietNotices.Holds(quiet, WorkflowRunId.From("nightly-2@3:12"), NodeId.From("say_done")));
    }

    [Fact]
    public void No_list_and_an_empty_list_hold_nothing()
    {
        Assert.False(QuietNotices.Holds(quiet: null, _run, NodeId.From("say_done")));
        Assert.False(QuietNotices.Holds([], _run, NodeId.From("say_done")));
    }
}
