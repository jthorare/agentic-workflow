using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Interpolation;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Workflow.Code;

namespace Aw.Sindri.Tests.Graph.Ops;

/// <summary>The three flagship reviews between the plan and the owner's question in 'board-plan-build' (#7655).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCommitteeTests : IClassFixture<RoslynWarmup>
{
    private static readonly string[] _seats = ["committee_claude", "committee_codex", "committee_antigravity"];

    public BoardCommitteeTests(RoslynWarmup warmup)
    {
        ArgumentNullException.ThrowIfNull(warmup);
    }

    private static GraphSpec Spec => GraphTemplates.Find("board-plan-build")!.Spec;

    [Fact]
    public void Three_harnesses_review_the_plan_apart_before_the_owner_is_asked()
    {
        var spec = Spec;

        Assert.Equal(_seats, spec.Edges.Where(static e => e.From.Value == "work").Select(static e => e.To.Value), StringComparer.Ordinal);
        Assert.Equal(_seats, spec.Edges.Where(static e => e.To.Value == "committee").Select(static e => e.From.Value), StringComparer.Ordinal);
        Assert.Equal(["claude-code", "codex", "antigravity"], _seats.Select(id => Config(spec, id)["agent"]!.GetValue<string>()), StringComparer.Ordinal);
        var asked = Assert.Single(spec.Edges, static e => e.To.Value == "decision");
        Assert.Equal(("agreed", "true"), (asked.From.Value, asked.Output));
    }

    [Fact]
    public void A_reviewer_runs_on_the_pin_or_a_strong_model_and_writes_nothing()
    {
        Assert.All(_seats, static id =>
        {
            var config = Config(Spec, id);
            Assert.Null(config["model"]);   // a named model would be refused beside another workflow.agent.pin
            Assert.Null(config["allowPush"]);
            Assert.Equal(ModelTier.Strong, RiskFloors.FloorOf(config["prompt"]!.GetValue<string>()));
        });
    }

    // why: with 'continue' a failed review would leave only "has no value" as the reason; 'stop' ends the run with the review step's own error
    [Fact]
    public void A_review_step_that_fails_stops_the_run() =>
        Assert.All(_seats, static id => Assert.Null(Spec.Nodes.Single(n => n.Id.Value == id).OnFailure));

    [Fact]
    public void Three_passing_reviews_let_the_plan_on()
    {
        var merged = Merge(static _ => { });

        Assert.True(merged["passed"]!.GetValue<bool>());
        Assert.Equal(string.Empty, merged["blockers"]!.GetValue<string>());
        Assert.Contains("codex (flagship) PASS: None", merged["report"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("verdict", "\"NEEDS_WORK\"", "codex says NEEDS_WORK with 0 CRITICAL and 0 HIGH")]
    [InlineData("high", "1", "codex says PASS with 0 CRITICAL and 1 HIGH")]
    [InlineData("critical", "2", "codex says PASS with 2 CRITICAL and 0 HIGH")]
    [InlineData("harness", "\"claude-code\"", "codex dropped out: claude-code reviewed in its place")]
    [InlineData("harness", "null", "codex dropped out: its review is not complete")]
    [InlineData("model", "\" \"", "codex dropped out: its review is not complete")]
    [InlineData("verdict", "\"fine\"", "codex dropped out: its review is not complete")]
    [InlineData("high", "\"none\"", "codex dropped out: its review is not complete")]
    [InlineData("findings", "null", "codex dropped out: its review is not complete")]
    public void One_bad_review_stops_the_plan_and_is_named(string field, string json, string blocker)
    {
        var merged = Merge(reviews => reviews["committee_codex"]![field] = JsonNode.Parse(json));

        Assert.False(merged["passed"]!.GetValue<bool>());
        Assert.Equal(blocker, merged["blockers"]!.GetValue<string>());
    }

    [Fact]
    public void A_missing_review_stops_the_plan()
    {
        var merged = Merge(static reviews => reviews["committee_antigravity"] = new JsonObject());

        Assert.Equal("antigravity dropped out: its review is not complete", merged["blockers"]!.GetValue<string>());
    }

    private static JsonObject Config(GraphSpec spec, string id) => spec.Nodes.Single(n => n.Id.Value == id).Config;

    private static JsonObject Merge(Action<JsonObject> change)
    {
        var spec = Spec;
        var reviews = new JsonObject();
        foreach (var id in _seats)
        {
            reviews[id] = new JsonObject
            {
                ["harness"] = Config(spec, id)["agent"]!.GetValue<string>(),
                ["model"] = "flagship",
                ["verdict"] = "PASS",
                ["critical"] = 0,
                ["high"] = 0,
                ["findings"] = "None",
            };
        }

        change(reviews);
        var merge = Config(spec, "committee");
        var input = Template.Render(merge["input"]!.GetValue<string>(), key => reviews[key.Split('.')[0]]);
        var result = InProcessCodePort.Execute(merge["code"]!.GetValue<string>(), input!.ToJsonString(), TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        return JsonNode.Parse(result.Value)!.AsObject();
    }
}
