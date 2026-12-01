using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>
/// #4774: inside a for_each body the "/" field picker also offers what the engine resolves there: item, itemIndex and the workflow's fields. A workflow of five steps:
/// start (manual) -> each (for_each) -> body (code) -> gather (collect) -> after (code). The body and the collect run once per item; start, each and after do not.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class FieldPickerLoopRowsTests
{
    private static readonly string[] _loopReferences = ["item", "itemIndex", "workflow.id", "workflow.name", "workflow.runId", "workflow.revision"];

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<OpsEditor> EditorOn(string selected)
    {
        _f.Server.WorkflowBlocksAnswer = RouteAnswer.Api("workflows-blocks", "listed");
        var found = Golden("workflows-slug", "found");
        var spec = found["spec"]!;
        spec["nodes"] = JsonNode.Parse("""[{"id":"start","type":"manual","config":{}},{"id":"each","type":"for_each","config":{"items":"{{trigger.payload}}"}},{"id":"body","type":"code","config":{"code":"return 1;"}},{"id":"gather","type":"collect","config":{}},{"id":"after","type":"code","config":{"code":"return 2;"}}]""");
        spec["edges"] = JsonNode.Parse("""[{"from":"start","to":"each"},{"from":"each","to":"body"},{"from":"body","to":"gather"},{"from":"gather","to":"after"}]""");
        _f.Server.WorkflowAnswers[Slug] = new RouteAnswer(HttpStatusCode.OK, found.ToJsonString());
        var editor = new OpsEditor(_f.Server);
        await editor.Load(Url, Slug, Token);
        editor.Select(selected);
        return editor;
    }

    private static string[] References(IEnumerable<FieldPickerRowViewModel> rows) => [.. rows.Select(static r => r.Reference)];

    [Fact]
    public async Task A_step_in_the_loop_body_offers_item_itemIndex_and_the_workflow_fields()
    {
        var editor = await EditorOn("body");

        var (rows, _) = editor.OpenPicker();
        var references = References(rows);

        Assert.All(_loopReferences, r => Assert.Contains(r, references, StringComparer.Ordinal));
        Assert.Contains("trigger.payload", references, StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_collect_runs_per_item_so_it_offers_them_too()
    {
        var editor = await EditorOn("gather");

        var (rows, _) = editor.OpenPicker();

        Assert.All(_loopReferences, r => Assert.Contains(r, References(rows), StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_new_step_after_a_body_step_offers_them()
    {
        var editor = await EditorOn("after");
        var block = editor.Groups.SelectMany(static g => g.Blocks).Single(static b => string.Equals(b.Type, "code", StringComparison.Ordinal));
        editor.BeginNewStep(block, "fresh", "body");

        var (rows, _) = editor.OpenPicker();

        Assert.All(_loopReferences, r => Assert.Contains(r, References(rows), StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_new_step_right_after_the_for_each_offers_them()
    {
        var editor = await EditorOn("after");
        var block = editor.Groups.SelectMany(static g => g.Blocks).Single(static b => string.Equals(b.Type, "code", StringComparison.Ordinal));
        editor.BeginNewStep(block, "fresh", "each");

        var (rows, _) = editor.OpenPicker();

        Assert.All(_loopReferences, r => Assert.Contains(r, References(rows), StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("each")]
    [InlineData("after")]
    public async Task A_step_outside_the_loop_offers_none_of_them(string selected)   // guard: passes before the fix
    {
        var editor = await EditorOn(selected);

        var (rows, _) = editor.OpenPicker();

        Assert.DoesNotContain(References(rows), static r => r.StartsWith("item", StringComparison.Ordinal) || r.StartsWith("workflow", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_new_step_after_the_collect_offers_none_of_them()   // guard: passes before the fix
    {
        var editor = await EditorOn("after");
        var block = editor.Groups.SelectMany(static g => g.Blocks).Single(static b => string.Equals(b.Type, "code", StringComparison.Ordinal));
        editor.BeginNewStep(block, "fresh", "gather");

        var (rows, _) = editor.OpenPicker();

        Assert.DoesNotContain(References(rows), static r => r.StartsWith("item", StringComparison.Ordinal) || r.StartsWith("workflow", StringComparison.Ordinal));
    }
}
