using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Node;

/// <summary>A node panel section that failed offers its own Retry (#3060): only that section's read runs again, and the button shows only on a failed section.</summary>
[Lane(TestLane.Unit)]
public sealed class NodeSectionRetryTests
{
    private const string Page = "surface:screen/schedule-week";
    private const string Submit = "action:schedule/submit";
    private const string Plan = "feature:planning.schedule";
    private const string Why = "Why";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static NodeEdge Edge(string from, string type, string to) => new(from, type, to, "test", Confirmed: true);

    private static NodeView View(string key, string kind, NodeEdge[] outs, NodeEdge[] ins) =>
        new("v1", new NodeInfo(key, kind, key, "test", Confirmed: true, "high", Confidence: 1.0), Aliases: [], Out: outs, In: ins);

    private static readonly Dictionary<string, NodeView> _nodes = new(StringComparer.Ordinal)
    {
        [Submit] = View(Submit, "action", [Edge(Submit, "on", Page), Edge(Submit, "expresses", Plan)], []),
        [Page] = View(Page, "surface", [], [Edge(Submit, "on", Page)]),
    };

    private static LensesView Lens()
    {
        var node = GoldenFiles.Node("context-lenses", "map-tabs");
        var read = AwJson.Deserialize<LensesView>(Encoding.UTF8.GetBytes(node.ToJsonString()), SindriApiClient.Json);
        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : string.Empty);
        return read.Value;
    }

    private static Result<LensesView>? Down() => Results.Failure<LensesView>(new Error("SND-CONTEXT-001", ErrorKind.Unavailable, "x"));

    // The panel plus what each route was asked: node reads and lens reads.
    private static (NodePanelViewModel Panel, List<string> NodeReads, List<string> WhyReads) Panel(Func<int, Task<Result<LensesView>?>> why)
    {
        List<string> nodeReads = [];
        List<string> whyReads = [];
        var panel = new NodePanelViewModel(_ => null, _ => { })
        {
            Loader = (key, _) =>
            {
                nodeReads.Add(key);
                return Task.FromResult<Result<NodeView>?>(_nodes.TryGetValue(key, out var v) ? Results.Success(v) : Results.Failure<NodeView>(new Error("SND-CONTEXT-001", ErrorKind.NotFound, "x")));
            },
            WhyLoader = (key, _) =>
            {
                whyReads.Add(key);
                return why(whyReads.Count);
            },
        };
        return (panel, nodeReads, whyReads);
    }

    private static NodeSectionViewModel Section(NodePanelViewModel panel, string heading) => panel.Sections.Single(s => string.Equals(s.Heading, heading, StringComparison.Ordinal));

    [Fact]
    public async Task Failed_why_section_retry_rereads_only_the_why()
    {
        var (panel, nodeReads, whyReads) = Panel(n => Task.FromResult(n == 1 ? Down() : Results.Success(Lens())));
        await panel.Open(Submit, Token);
        var failed = Section(panel, Why);
        Assert.True(failed.IsFailed);
        Assert.True(failed.CanRetry);

        await failed.Retry(Token);

        Assert.Equal([Submit], nodeReads);
        Assert.Equal([Submit, Submit], whyReads);
        var swapped = Section(panel, Why);
        Assert.False(swapped.IsFailed);
        Assert.True(swapped.HasRows);
        Assert.False(swapped.CanRetry);
    }

    [Fact]
    public async Task Failed_why_section_of_a_page_retry_rereads_only_the_why_not_the_actions()
    {
        var (panel, nodeReads, whyReads) = Panel(n => Task.FromResult(n == 1 ? Down() : Results.Success(Lens())));
        await panel.Open(Page, Token);
        Assert.Equal([Page, Submit], nodeReads);
        var failed = Section(panel, Why);
        Assert.True(failed.CanRetry);

        await failed.Retry(Token);

        Assert.Equal([Page, Submit], nodeReads);
        Assert.Equal([Page, Page], whyReads);
        Assert.False(Section(panel, Why).IsFailed);
    }

    [Fact]
    public async Task Retry_hidden_while_the_section_loads_and_when_it_did_not_fail()
    {
        var gate = new TaskCompletionSource<Result<LensesView>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (panel, _, _) = Panel(n => n == 1 ? Task.FromResult(Down()) : gate.Task);
        await panel.Open(Submit, Token);
        Assert.True(Section(panel, Why).CanRetry);
        Assert.All(panel.Sections.Where(s => !string.Equals(s.Heading, Why, StringComparison.Ordinal)), s => Assert.False(s.CanRetry));

        var retrying = Section(panel, Why).Retry(Token);

        Assert.True(Section(panel, Why).IsLoading);
        Assert.False(Section(panel, Why).CanRetry);
        gate.SetResult(Results.Success(Lens()));
        await retrying;
        Assert.False(Section(panel, Why).CanRetry);
    }

    [Fact]
    public async Task Retry_raises_no_panel_change_but_Sections()
    {
        var (panel, _, _) = Panel(n => Task.FromResult(n == 1 ? Down() : Results.Success(Lens())));
        await panel.Open(Submit, Token);
        List<string> raised = [];
        panel.PropertyChanged += (_, e) => raised.Add(e.PropertyName ?? string.Empty);

        await Section(panel, Why).Retry(Token);

        Assert.NotEmpty(raised);
        Assert.All(raised, name => Assert.Equal(nameof(NodePanelViewModel.Sections), name));
    }
}
