using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Workflows;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>The December list and its scheduled and older-server variants, at both reported widths (#5227).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkflowsHistoryFramesTests : FrameHost
{
    private static readonly string[] _manualNames = ["build", "lint", "bundle", "review", "sync", "format"];

    private JsonObject Entry(string slug, string name, string? result = null)
    {
        var at = Clock.GetUtcNow().AddMinutes(-3).ToString("O", CultureInfo.InvariantCulture);
        var recent = new JsonArray();
        if (result is not null)
        {
            recent.Add(new JsonObject { ["run"] = slug + "@1:1", ["status"] = result, ["startedAt"] = at, ["seconds"] = 8 });
        }

        return new JsonObject
        {
            ["slug"] = slug,
            ["name"] = name,
            ["activeRevision"] = 1,
            ["latestRevision"] = 1,
            ["changedBy"] = "owner",
            ["changedAt"] = at,
            ["trigger"] = "By hand",
            ["recent"] = recent,
        };
    }

    private async Task<Window> ShowRows(int width, JsonArray rows, string variant)
    {
        Server.WorkflowsAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, new JsonObject { ["workflows"] = rows }.ToJsonString());
        var (window, shell) = await Connected(width: width, height: 900);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count == rows.Count && Visible(window, "WorkflowRows"));
        Frame(window, variant + "-" + width.ToString(CultureInfo.InvariantCulture), "wf-history-");
        return window;
    }

    private static Border Row(Window window, string slug) => window.GetVisualDescendants().OfType<Border>()
        .Single(b => b.Name == "WorkflowRow" && b.DataContext is WorkflowRowViewModel model && model.Slug == slug);

    private static IEnumerable<TextBlock> Words(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible);

    private static void Under(Window window, string heading, Control value)
    {
        var head = Words(window).Single(t => t.Classes.Contains("column-head") && t.Text == heading);
        var left = head.TranslatePoint(default, window)!.Value.X;
        var start = value.TranslatePoint(default, window)!.Value.X;
        Assert.True(value.IsEffectivelyVisible && value.Bounds.Width > 0, heading + " has no visible value");
        Assert.InRange(start, left - 1, left + 1);
        Assert.True(start + value.Bounds.Width <= Math.Min(window.Bounds.Width, left + head.Bounds.Width) + 1, heading + " overflows");
    }

    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task Manual_results_line_up_and_explain_absent_runs(int width) => OnUi(async () =>
    {
        var rows = new JsonArray(Entry("check", "Check build", "failed"), Entry("audit", "Audit files", "succeeded"));
        foreach (var name in _manualNames)
        {
            rows.Add(Entry(name, "Manual " + name));
        }

        var window = await ShowRows(width, rows, "manual");
        var failed = Row(window, "check");
        Under(window, "Name", Words(failed).Single(t => t.Text == "Check build"));
        Under(window, "Trigger", Words(failed).Single(t => t.Text == "By hand"));
        Under(window, "Last run", Named<Control>(failed, "RowLastRun"));
        Under(window, "Last 10 runs", Named<Control>(failed, "RowStrip"));
        Under(window, "State", Words(failed).Single(t => t.Text == "Active"));
        Assert.Contains(Words(failed), t => t.Text?.StartsWith("Failed", StringComparison.Ordinal) == true);
        if (width == 1728)
        {
            Under(window, "Next run", Words(failed).Single(t => t.Text == "Not scheduled"));
        }

        var never = Row(window, "lint");
        Assert.Contains(Words(never), t => t.Text == "Never run");
        Assert.False(Visible(never, "RunBar"));
    });

    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task Missing_history_is_distinct_from_no_runs_and_schedule_is_preserved(int width) => OnUi(async () =>
    {
        var older = Entry("old", "Import logs");
        _ = older.Remove("recent");
        var scheduled = Entry("daily", "Daily summary");
        var next = Clock.GetLocalNow().AddMinutes(30);
        scheduled["trigger"] = "Every day";
        scheduled["nextRunAt"] = next.ToString("O", CultureInfo.InvariantCulture);
        var window = await ShowRows(width, new JsonArray(older, scheduled), "mixed");
        Assert.Contains(Words(Row(window, "old")), t => t.Text?.Contains("unavailable", StringComparison.OrdinalIgnoreCase) == true);
        Assert.DoesNotContain(Words(Row(window, "old")), t => t.Text == "Never run");
        Assert.Contains(Words(Row(window, "daily")), t => t.Text == "Never run");
        if (width == 1728)
        {
            var time = next.ToString("H:mm", CultureInfo.InvariantCulture);
            Under(window, "Next run", Words(Row(window, "daily")).Single(t => t.Text == time));
        }
    });
}
