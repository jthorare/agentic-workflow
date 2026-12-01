using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>
/// #3033: the rows of the "/" field picker. A workflow of three steps: start (manual, the trigger) -> agent (run_agent, "Check the repos") -> post (code). The rows of a step are the
/// trigger's outputs and every step upstream of it, never the step itself or one downstream; names and types are there at once and the last run's values fill in after.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class FieldPickerRowsTests
{
    private const string LastRun = "morning-check@1:3";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<OpsEditor> EditorOn(string selected, string? lastRun = LastRun)
    {
        _f.Server.WorkflowBlocksAnswer = RouteAnswer.Api("workflows-blocks", "listed");
        var found = Golden("workflows-slug", "found");
        var spec = found["spec"]!;
        spec["nodes"] = JsonNode.Parse("""[{"id":"start","type":"manual","config":{}},{"id":"agent","type":"run_agent","title":"Check the repos","config":{"prompt":"x"}},{"id":"post","type":"code","config":{"code":"return 1;"}}]""");
        spec["edges"] = JsonNode.Parse("""[{"from":"start","to":"agent"},{"from":"agent","to":"post"}]""");
        _f.Server.WorkflowAnswers[Slug] = new RouteAnswer(HttpStatusCode.OK, found.ToJsonString());
        var editor = new OpsEditor(_f.Server) { LastRunId = () => lastRun };
        await editor.Load(Url, Slug, Token);
        editor.Select(selected);
        return editor;
    }

    private void ServeLastRun()
    {
        var run = Golden("workflow-runs-run", "finished");
        run["id"] = LastRun;
        var nodes = run["nodes"]!.AsArray();
        nodes[0]!["output"] = JsonNode.Parse("""{"payload":{"pr":7}}""");
        nodes[1]!["node"] = "agent";
        nodes[1]!["output"] = JsonNode.Parse("""{"summary":"no drift","drifted":false}""");
        _f.Server.WorkflowRunAnswers[LastRun] = new RouteAnswer(HttpStatusCode.OK, run.ToJsonString());
    }

    private static string[] References(IEnumerable<FieldPickerRowViewModel> rows) => [.. rows.Select(static r => r.Reference)];

    [Fact]
    public async Task A_step_after_the_agent_lists_the_trigger_first_then_the_agents_outputs()
    {
        var editor = await EditorOn("post");

        var (rows, _) = editor.OpenPicker();
        var references = References(rows);

        Assert.Equal("trigger.payload", references[0]);
        Assert.Contains("agent.summary", references, StringComparer.Ordinal);
        Assert.Contains("agent.drifted", references, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_step_never_lists_itself_or_a_step_downstream_of_it()
    {
        var editor = await EditorOn("agent");

        var (rows, _) = editor.OpenPicker();

        Assert.Equal(["trigger.payload"], References(rows), StringComparer.Ordinal);   // not agent.* (itself) and not post.result (downstream)
    }

    [Fact]
    public async Task The_trigger_has_nothing_to_read()
    {
        var editor = await EditorOn("start");

        var (rows, _) = editor.OpenPicker();

        Assert.Empty(rows);
    }

    [Fact]
    public async Task A_row_names_its_step_by_title_and_shows_the_type_before_any_value_arrives()
    {
        var editor = await EditorOn("post", lastRun: null);

        var (rows, filled) = editor.OpenPicker();
        await filled;
        var summary = rows.Single(static r => string.Equals(r.Reference, "agent.summary", StringComparison.Ordinal));

        Assert.Equal("Check the repos", summary.StepTitle);
        Assert.Equal("summary", summary.Field);
        Assert.Equal("string", summary.Type);
        Assert.Null(summary.Sample);
        Assert.Equal("string", summary.DetailText);
        Assert.Equal("When called", rows.First(static r => string.Equals(r.Reference, "trigger.payload", StringComparison.Ordinal)).StepTitle);
        Assert.Equal("object", rows.First(static r => string.Equals(r.Reference, "trigger.payload", StringComparison.Ordinal)).Type);   // "object?" shows without the question mark
    }

    [Fact]
    public async Task The_last_runs_values_fill_in_after_the_names()
    {
        ServeLastRun();
        var held = new TaskCompletionSource();
        _f.Server.WorkflowRunGates[LastRun] = held;   // the run read waits, so the names are seen before any value
        var editor = await EditorOn("post");

        var (rows, filled) = editor.OpenPicker();
        var summary = rows.Single(static r => string.Equals(r.Reference, "agent.summary", StringComparison.Ordinal));
        Assert.Null(summary.Sample);   // names show at once
        held.SetResult();
        await filled;

        Assert.Equal("no drift", summary.Sample);
        Assert.Equal("= no drift", summary.DetailText);
        Assert.Equal("false", rows.Single(static r => string.Equals(r.Reference, "agent.drifted", StringComparison.Ordinal)).Sample);
        Assert.Equal("""{"pr":7}""", rows.Single(static r => string.Equals(r.Reference, "trigger.payload", StringComparison.Ordinal)).Sample);
        Assert.Null(rows.Single(static r => string.Equals(r.Reference, "agent.branch", StringComparison.Ordinal)).Sample);   // the run held no branch: the row keeps its type
        Assert.Equal("string", rows.Single(static r => string.Equals(r.Reference, "agent.branch", StringComparison.Ordinal)).DetailText);
    }

    [Fact]
    public async Task A_last_run_that_cannot_be_read_leaves_the_types()
    {
        _f.Server.WorkflowRunAnswers[LastRun] = new RouteAnswer(HttpStatusCode.NotFound, "{}");
        var editor = await EditorOn("post");

        var (rows, filled) = editor.OpenPicker();
        await filled;

        Assert.All(rows, static r => Assert.Null(r.Sample));
    }

    [Fact]
    public async Task A_new_step_after_the_agent_reads_the_agent_and_the_trigger_but_not_itself()
    {
        var editor = await EditorOn("post");
        var block = editor.Groups.SelectMany(static g => g.Blocks).Single(static b => string.Equals(b.Type, "code", StringComparison.Ordinal));
        editor.BeginNewStep(block, "fresh", "agent");

        var (rows, _) = editor.OpenPicker();
        var references = References(rows);

        Assert.Contains("trigger.payload", references, StringComparer.Ordinal);
        Assert.Contains("agent.summary", references, StringComparer.Ordinal);
        Assert.DoesNotContain(references, static r => r.StartsWith("fresh.", StringComparison.Ordinal) || r.StartsWith("post.", StringComparison.Ordinal));
    }
}
