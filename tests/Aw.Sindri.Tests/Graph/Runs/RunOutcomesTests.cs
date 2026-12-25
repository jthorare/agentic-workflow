using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Tests.Graph.Runs;

[Lane(TestLane.Unit)]
public sealed class RunOutcomesTests
{
    private static readonly DateTimeOffset _start = new(2026, 12, 24, 8, 0, 0, TimeSpan.Zero);

    private static readonly GraphSpec _spec = new(
        Version: 1,
        Name: "o",
        Description: null,
        Concurrency: null,
        Resources: null,
        Nodes: [Node("first", "run_outcome"), Node("second", "run_outcome"), Node("other", "code")],
        Edges: []);

    [Fact]
    public void The_last_outcome_step_that_ran_counts()
    {
        var outcome = RunOutcomes.Of(_spec, [Row("second", Json("done", "early"), 1), Row("first", Json("stopped", "late"), 2)]);

        Assert.Equal(new RunOutcome("stopped", "late", "workflow"), outcome);
    }

    [Fact]
    public void A_run_without_the_block_or_whose_block_did_not_succeed_has_none()
    {
        Assert.Null(RunOutcomes.Of(_spec, [Row("other", Json("done", "not a block"), 1), Row("first", Json("done", "skipped"), 2) with { Status = NodeRunStatus.Skipped }]));
        Assert.Null(RunOutcomes.Of(spec: null, [Row("first", Json("done", "x"), 1)]));
        Assert.Null(RunOutcomes.Of(_spec, [Row("first", "\"[blocked]\"", 1)]));
    }

    [Fact]
    public void An_unknown_stored_kind_passes_through_unchanged() =>
        Assert.Equal("paused", RunOutcomes.Of(_spec, [Row("first", Json("paused", "x"), 1)])!.Kind);

    [Fact]
    public void The_text_is_one_line_of_at_most_200_characters()
    {
        var outcome = RunOutcomes.Of(_spec, [Row("first", Json("done", "a\\nb" + new string('c', 300)), 1)])!;

        Assert.Equal(200, outcome.Text.Length);
        Assert.StartsWith("a bccc", outcome.Text, StringComparison.Ordinal);
        Assert.EndsWith("…", outcome.Text, StringComparison.Ordinal);
    }

    private static string Json(string kind, string text) => $$"""{"kind":"{{kind}}","text":"{{text}}","by":"workflow"}""";

    private static GraphNode Node(string id, string type) => new(NodeId.From(id), type, Title: null, []);

    private static NodeRun Row(string node, string output, int minute) =>
        new(WorkflowRunId.From("o@1:1"), NodeId.From(node), 0, NodeRunStatus.Succeeded, Input: null, output, Truncated: false, Error: null, Usage: null, StartedAt: _start, EndedAt: _start.AddMinutes(minute));
}
