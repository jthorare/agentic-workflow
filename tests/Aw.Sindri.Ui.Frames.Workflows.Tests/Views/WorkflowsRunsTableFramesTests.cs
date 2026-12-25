using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>#3683 frame wf-runs at 1440 and 1000: the runs table has Time, Trigger, Revision, Duration and Result columns and no run id, a status and a date filter with the count, a tick box per run, and Compare 2 once two are ticked.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkflowsRunsTableFramesTests : FrameHost
{
    private JsonObject Run(int n, string status, TimeSpan ago, string trigger)
    {
        var started = Clock.GetUtcNow() - ago;
        return new JsonObject
        {
            ["id"] = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"morning-check@2:{n}"),
            ["revision"] = 2,
            ["status"] = status,
            ["trigger"] = trigger,
            ["startedAt"] = started.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            ["endedAt"] = started.AddSeconds(10).ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            ["error"] = status == "failed" ? "boom" : null,
            ["seconds"] = 10,
            ["result"] = status == "failed" ? "tell failed: the notification was not delivered" : "Sum is 3",
        };
    }

    private async Task<(Window Window, ShellViewModel Shell)> Opened(double width)
    {
        Server.WorkflowRunsAnswers[Slug] = new RouteAnswer(System.Net.HttpStatusCode.OK, new JsonObject
        {
            ["slug"] = Slug,
            ["runs"] = new JsonArray(Run(3, "failed", TimeSpan.FromMinutes(22), "schedule"), Run(2, "succeeded", TimeSpan.FromHours(2), "cli"), Run(1, "failed", TimeSpan.FromHours(7), "manual")),
        }.ToJsonString());
        var (window, shell) = await Connected(width: width, height: 900);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows page never read the list");
        await shell.Workflows.OpenWorkflow(Slug, CancellationToken.None);
        await Until(window, () => shell.Workflows.Runs.Rows.Count == 3 && Visible(window, "RunRows"), "the runs never showed");
        Settle(window);
        return (window, shell);
    }

    private static List<string> Visibles(Window window, string name) =>
        [.. window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == name && t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty)];

    // The column heads share one name scope, so they are found by their class, not a name.
    private static List<string> ClassVisibles(Window window, string cls) =>
        [.. window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains(cls) && t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty)];

    [Theory]
    [InlineData(1440)]
    [InlineData(1000)]
    public Task The_table_has_its_columns_and_cells_and_never_a_run_id(double width) => OnUi(async () =>
    {
        var (window, _) = await Opened(width);

        Assert.Equal(["Time", "Trigger", "Revision", "Duration", "Result"], ClassVisibles(window, "run-column-head"), StringComparer.Ordinal);
        Assert.Equal(["22m ago", "2h ago", "7h ago"], Visibles(window, "RunTime"), StringComparer.Ordinal);
        Assert.Equal(["On schedule", "From the CLI", "By hand"], Visibles(window, "RunTrigger"), StringComparer.Ordinal);
        Assert.Equal(["r2", "r2", "r2"], Visibles(window, "RunRevision"), StringComparer.Ordinal);
        Assert.Equal(["10 s", "10 s", "10 s"], Visibles(window, "RunDuration"), StringComparer.Ordinal);
        Assert.Contains("tell failed: the notification was not delivered", Visibles(window, "RunResult"), StringComparer.Ordinal);
        var rows = Named<ItemsControl>(window, "RunRows");
        Assert.DoesNotContain(rows.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && (t.Text ?? string.Empty).Contains("morning-check@", StringComparison.Ordinal));
        Assert.True(rows.Bounds.Width <= window.Bounds.Width, "the table is wider than the window");
    });

    [Fact]
    public Task The_filters_narrow_the_rows_and_the_count_follows() => OnUi(async () =>
    {
        var (window, shell) = await Opened(1440);
        Assert.Equal("3 runs", Named<TextBlock>(window, "RunsCount").Text);

        shell.Workflows.Runs.SetStatusFilter("failed");
        await Until(window, () => Named<TextBlock>(window, "RunsCount").Text == "2 of 3 runs", "the count never followed the filter");

        Assert.True(Visible(window, "RunsClearFilters"));
        Assert.Equal(2, Visibles(window, "RunTime").Count);
    });

    [Fact]
    public Task Ticking_two_runs_shows_Compare_2() => OnUi(async () =>
    {
        var (window, shell) = await Opened(1440);
        Assert.False(Visible(window, "RunsCompare"));

        var ticks = Named<ItemsControl>(window, "RunRows").GetVisualDescendants().OfType<CheckBox>().Where(c => c.Name == "RunTick").ToList();
        ticks[0].IsChecked = true;
        ticks[2].IsChecked = true;

        await Until(window, () => Visible(window, "RunsCompare"), "Compare never showed");
        Assert.Equal("Compare 2", Named<Button>(window, "RunsCompare").Content);
        Assert.Equal(2, shell.Workflows.Runs.SelectedCount);
    });

    [Fact]
    public Task At_text_scale_1_3_a_run_row_holds_its_content() => OnUi(async () =>
    {
        var (window, _) = await Opened(1000);

        await WorkflowsFitAsserts.AtScale(1.3, () =>
        {
            Settle(window);
            foreach (var row in window.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "RunRow" && b.IsEffectivelyVisible))
            {
                WorkflowsFitAsserts.AssertNothingClips(row, "a run row");
            }

            return Task.CompletedTask;
        });
    });

    [Fact]
    public Task A_workflow_with_no_runs_shows_only_the_empty_line() => OnUi(async () =>
    {
        Server.WorkflowRunsAnswers[Slug] = RouteAnswer.Api("workflows-slug-runs", "list-empty");
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows page never read the list");
        await shell.Workflows.OpenWorkflow(Slug, CancellationToken.None);
        await Until(window, () => Visible(window, "RunsEmptyName"), "the empty line never showed");
        Settle(window);

        Assert.False(Visible(window, "RunsCount"), "the filter bar shows over an empty runs list");
        Assert.Empty(ClassVisibles(window, "run-column-head"));
    });

    // #3360 (#3239 sweep): a run row has one focus stop on its frame like WorkflowRow, not a second stop on its time button, and Enter or Space opens the run.
    [Fact]
    public Task A_run_row_has_one_focus_stop_on_its_frame_and_Enter_or_Space_opens_the_run() => OnUi(async () =>
    {
        Server.WorkflowRunAnswers["morning-check@2:3"] = RouteAnswer.Api("workflow-runs-run", "finished");
        var (window, shell) = await Opened(1440);
        var row = window.GetVisualDescendants().OfType<Border>().First(b => string.Equals(b.Name, "RunRow", StringComparison.Ordinal) && b.IsEffectivelyVisible);
        var title = row.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("row-title"));

        Assert.True(row.Focusable);
        Assert.False(title.Focusable, "the row draws the focus ring, not the time button");
        Assert.True(row.Focus(NavigationMethod.Tab));
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, keySymbol: null);
        await Until(window, () => shell.Workflows.IsRun && string.Equals(shell.Workflows.Run.Id, "morning-check@2:3", StringComparison.Ordinal), "Enter on the run row never opened the run");

        Named<Button>(window, "WorkflowsBack").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => shell.Workflows.IsRuns && window.FocusManager?.GetFocusedElement() is Border focused && string.Equals(focused.Name, "RunRow", StringComparison.Ordinal), "Back never returned focus to the first run row");

        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, keySymbol: null);
        await Until(window, () => shell.Workflows.IsRun, "Space on the run row never opened the run");
    });
}
