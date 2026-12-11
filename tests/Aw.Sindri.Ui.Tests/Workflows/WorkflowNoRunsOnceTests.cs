using Aw.Kernel.Testing;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>A workflow with no runs says so once, in the runs card; the line beside the buttons stays empty (#2970).</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowNoRunsOnceTests
{
    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_workflow_that_never_ran_has_no_text_beside_the_buttons()
    {
        _f.ServeRuns("list-empty");
        var page = await _f.Shown(Token);

        await page.OpenWorkflow(Slug, Token);

        Assert.Equal("No runs yet.", page.Runs.EmptyText, StringComparer.Ordinal);   // the one message, in the runs card
        Assert.Equal(string.Empty, page.Runs.Head, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_workflow_that_never_ran_says_so_in_the_line_under_its_name()
    {
        _f.ServeRuns("list-empty");
        var page = await _f.Shown(Token);

        await page.OpenWorkflow(Slug, Token);

        Assert.EndsWith(" · never run", page.Runs.DetailText, StringComparison.Ordinal);   // above the fold: the runs card is below the graph
    }

    [Fact]
    public async Task A_workflow_with_runs_does_not_say_never_run()
    {
        var page = await _f.Shown(Token);

        await page.OpenWorkflow(Slug, Token);

        Assert.DoesNotContain("never run", page.Runs.DetailText, StringComparison.Ordinal);
    }
}
