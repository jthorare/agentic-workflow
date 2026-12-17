using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Workflows;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>
/// #5227: at 1728 and 1000 px every column head of the workflows list starts at the x its values start at in every row, the lead (icon) gutter included, and a row ends inside
/// the list. A row that never ran says "Never ran", a row without history says "History unavailable", and a failed last run is words in the Last run cell. Manual and scheduled
/// rows are shown together, with an active workflow whose last run failed.
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkflowsListAlignFramesTests : FrameHost
{
    private static readonly (string Head, string Cell)[] _columns =
        [("Name", "RowName"), ("Trigger", "RowTrigger"), ("Last run", "RowLastRunCell"), ("Next run", "RowNextRunCell"), ("Last 10 runs", "RowStripCell"), ("State", "RowState")];

    private string At(TimeSpan before) => (Clock.GetUtcNow() - before).ToString("O", CultureInfo.InvariantCulture);

    private JsonObject Row(string slug, string name, string trigger, string? last = null, string? next = null, int bars = 0, bool history = true, int? active = 1, bool? paused = null)
    {
        var row = new JsonObject { ["slug"] = slug, ["name"] = name, ["activeRevision"] = active, ["latestRevision"] = 1, ["changedBy"] = "owner", ["changedAt"] = At(TimeSpan.FromDays(3)), ["trigger"] = trigger, ["paused"] = paused, ["nextRunAt"] = next };
        if (last is not null)
        {
            row["lastRun"] = new JsonObject { ["run"] = slug + "@1:9", ["status"] = last, ["at"] = At(TimeSpan.FromMinutes(3)) };
        }

        if (history)
        {
            var recent = new JsonArray();
            for (var i = 0; i < bars; i++)
            {
                recent.Add(new JsonObject { ["run"] = string.Create(CultureInfo.InvariantCulture, $"{slug}@1:{bars - i}"), ["status"] = i == 0 ? last : "succeeded", ["startedAt"] = At(TimeSpan.FromMinutes(3 + (20 * i))), ["seconds"] = 10 });
            }

            row["recent"] = recent;
        }

        return row;
    }

    private async Task<Window> Shown(double width)
    {
        Server.WorkflowsAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, new JsonObject
        {
            ["workflows"] = new JsonArray(
                Row("flaky", "Flaky checker", "By hand", last: "failed", bars: 10),   // active, by hand, last run failed
                Row("nightly", "Nightly main gate with a name long enough to end in an ellipsis before the Trigger column at any width", "Every night 2:00", last: "failed", next: At(-TimeSpan.FromHours(2)), bars: 4),
                Row("sum", "Sum numbers", "Every 20 min", last: "succeeded", next: At(-TimeSpan.FromMinutes(18)), bars: 3),
                Row("gate", "Weekly report", "Every Monday 9:00", active: null, paused: true),
                Row("fresh", "Fresh one", "By hand"),
                Row("legacy", "Legacy one", "By hand", history: false)),
        }.ToJsonString());
        var (window, shell) = await Connected(width: width, height: 900);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count == 6 && Visible(window, "WorkflowRows"), "the list never showed its rows");
        Settle(window);
        return window;
    }

    private static List<Border> Rows(Window window) => [.. window.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "WorkflowRow")];

    private static Border RowOf(Window window, string slug) => Rows(window).Single(r => string.Equals(((WorkflowRowViewModel)r.DataContext!).Slug, slug, StringComparison.Ordinal));

    private static Control Cell(Border row, string name) => row.GetVisualDescendants().OfType<Control>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private static double Left(Visual visual, Window window) => visual.TranslatePoint(default, window)!.Value.X;

    private static string? ShownText(Border row, string name) => row.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(t => string.Equals(t.Name, name, StringComparison.Ordinal) && t.IsEffectivelyVisible)?.Text;

    [Theory]
    [InlineData(1728)]
    [InlineData(1440)]
    [InlineData(1000)]
    public Task Every_head_starts_where_its_values_start_in_every_row_and_a_row_ends_inside_the_list(double width) => OnUi(async () =>
    {
        var window = await Shown(width);

        var heads = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("column-head") && t.IsEffectivelyVisible).ToDictionary(t => t.Text ?? string.Empty, StringComparer.Ordinal);
        Assert.Contains("Name", heads.Keys);
        Assert.Contains("State", heads.Keys);
        var headsPanel = window.GetVisualDescendants().OfType<StackPanel>().Single(p => string.Equals(p.Name, "WorkflowColumns", StringComparison.Ordinal));
        var rows = Rows(window);
        Assert.Equal(6, rows.Count);
        foreach (var row in rows)
        {
            var slug = ((WorkflowRowViewModel)row.DataContext!).Slug;
            Assert.Equal(Left(headsPanel.Children[0], window), Left(Cell(row, "RowLead"), window), 0.5);   // the icon gutter
            foreach (var (head, cell) in _columns)
            {
                if (!heads.TryGetValue(head, out var block))
                {
                    Assert.False(Cell(row, cell).IsEffectivelyVisible, string.Create(CultureInfo.InvariantCulture, $"{slug}: the {head} cell shows under no head at {width}"));
                    continue;
                }

                var (headX, cellX) = (Left(block, window), Left(Cell(row, cell), window));
                Assert.True(Math.Abs(headX - cellX) <= 0.5, string.Create(CultureInfo.InvariantCulture, $"{slug} at {width}: the {head} head starts at x={headX}, its value at x={cellX}"));
            }

            var state = Cell(row, "RowState");
            var (stateRight, rowRight) = (Left(state, window) + state.Bounds.Width, Left(row, window) + row.Bounds.Width);
            Assert.True(stateRight <= rowRight + 0.5, string.Create(CultureInfo.InvariantCulture, $"{slug} at {width}: the State cell ends at x={stateRight}, past the row's end at x={rowRight}"));
            Assert.True(rowRight <= window.Bounds.Width + 0.5, string.Create(CultureInfo.InvariantCulture, $"{slug} at {width}: the row ends at x={rowRight}, past the window"));
        }
    });

    [Fact]
    public Task Never_ran_and_history_unavailable_read_as_different_words_and_neither_draws_strip_dashes() => OnUi(async () =>
    {
        var window = await Shown(1440);

        var (fresh, legacy, flaky) = (RowOf(window, "fresh"), RowOf(window, "legacy"), RowOf(window, "flaky"));
        Assert.Equal(((string?)"Never ran", (string?)null), (ShownText(fresh, "RowNeverRan"), ShownText(fresh, "RowHistory")));
        Assert.Equal(((string?)null, (string?)"History unavailable"), (ShownText(legacy, "RowNeverRan"), ShownText(legacy, "RowHistory")));
        Assert.Equal(((string?)null, (string?)null), (ShownText(flaky, "RowNeverRan"), ShownText(flaky, "RowHistory")));
        Assert.Equal((0, 0, 10), (Bars(fresh), Bars(legacy), Bars(flaky)));
    });

    [Fact]
    public Task The_Next_run_cell_is_a_time_for_a_schedule_and_a_reason_in_words_for_the_rest() => OnUi(async () =>
    {
        var window = await Shown(1440);

        Assert.Equal(((string?)null, (string?)"No schedule"), (ShownText(RowOf(window, "flaky"), "RowNextRun"), ShownText(RowOf(window, "flaky"), "RowNoNextRun")));
        Assert.Equal(((string?)null, (string?)"None while paused"), (ShownText(RowOf(window, "gate"), "RowNextRun"), ShownText(RowOf(window, "gate"), "RowNoNextRun")));
        var nightly = RowOf(window, "nightly");
        Assert.Null(ShownText(nightly, "RowNoNextRun"));
        Assert.False(string.IsNullOrEmpty(ShownText(nightly, "RowNextRun")));
    });

    [Theory]
    [InlineData(1440)]
    [InlineData(1000)]
    public Task An_active_workflow_whose_last_run_failed_says_Failed_in_words_in_its_Last_run_cell(double width) => OnUi(async () =>
    {
        var window = await Shown(width);

        foreach (var slug in new[] { "flaky", "nightly" })   // one by hand, one on a schedule
        {
            var row = RowOf(window, slug);
            var chip = row.GetVisualDescendants().OfType<StateChipView>().Single(c => string.Equals(c.Name, "RowLastRun", StringComparison.Ordinal));
            Assert.True(chip.IsEffectivelyVisible, slug + ": the Last run chip is hidden");
            Assert.StartsWith("Failed ", chip.Word, StringComparison.Ordinal);
            Assert.Contains(row.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && string.Equals(t.Text, "Active", StringComparison.Ordinal));
            Assert.Contains("last run failed", Avalonia.Automation.AutomationProperties.GetName(row), StringComparison.Ordinal);
        }
    });

    private static int Bars(Border row) => row.GetVisualDescendants().OfType<Border>().Count(b => string.Equals(b.Name, "RunBar", StringComparison.Ordinal) && b.IsEffectivelyVisible);
}
