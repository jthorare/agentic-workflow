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

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>Check the rendered controls and text in the December list and with a schedule alongside it (#5227).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkflowsListBoundsFramesTests : FrameHost
{
    private static readonly string[] _names = ["Check build", "Audit files", "Manual build", "Manual lint", "Manual bundle", "Manual review", "Manual sync", "Manual format"];

    private JsonArray Rows(bool mixed, DateTimeOffset next)
    {
        var at = Clock.GetUtcNow().AddMinutes(-3).ToString("O", CultureInfo.InvariantCulture);
        var rows = new JsonArray();
        for (var i = 0; i < _names.Length; i++)
        {
            var slug = "task-" + i.ToString(CultureInfo.InvariantCulture);
            var scheduled = mixed && i == 0;
            var recent = new JsonArray();
            if (i < 2)
            {
                recent.Add(new JsonObject { ["run"] = slug + "@1:1", ["status"] = i == 0 ? "failed" : "succeeded", ["startedAt"] = at, ["seconds"] = 8 });
            }

            rows.Add(new JsonObject
            {
                ["slug"] = slug,
                ["name"] = _names[i],
                ["activeRevision"] = 1,
                ["latestRevision"] = 1,
                ["changedBy"] = "owner",
                ["changedAt"] = at,
                ["trigger"] = scheduled ? "Every day" : "By hand",
                ["nextRunAt"] = scheduled ? next.ToString("O", CultureInfo.InvariantCulture) : null,
                ["lastRun"] = null,
                ["recent"] = recent,
            });
        }

        return rows;
    }

    [Theory]
    [InlineData(1728, false)]
    [InlineData(1000, false)]
    [InlineData(1728, true)]
    [InlineData(1000, true)]
    public Task Recent_only_failure_is_readable_and_cells_do_not_clip_or_overlap(int width, bool mixed) => OnUi(async () =>
    {
        var next = Clock.GetLocalNow().AddMinutes(30);
        Server.WorkflowsAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, new JsonObject { ["workflows"] = Rows(mixed, next) }.ToJsonString());
        var (window, shell) = await Connected(width: width, height: 900);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count == _names.Length && Visible(window, "WorkflowRows"));
        Frame(window, (mixed ? "mixed-" : "manual-") + width.ToString(CultureInfo.InvariantCulture), "wf-bounds-");

        var rows = Named<ItemsControl>(window, "WorkflowRows");
        var failed = rows.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "WorkflowRow" && b.DataContext is WorkflowRowViewModel model && model.Slug == "task-0");
        Assert.Contains(Words(failed), t => t.Text == "Active");
        Assert.Contains(Words(failed), t => t.Text == (mixed ? "Every day" : "By hand"));
        Assert.Contains(Words(Named<Control>(failed, "RowLastRun")), t => t.Text == "Failed 3m ago");

        var heads = Named<StackPanel>(window, "WorkflowColumns");
        Assert.Equal(width == 1728, Words(heads).Any(t => t.Text == "Next run"));
        Assert.Equal(width == 1728, Words(rows).Any(t => t.Text == "Not scheduled"));
        Assert.Equal(width == 1728 && mixed, Words(failed).Any(t => t.Text == next.ToString("H:mm", CultureInfo.InvariantCulture)));
        CheckBounds(window, heads, rows);
    });

    private static IEnumerable<TextBlock> Words(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text));

    private static void CheckBounds(Window window, StackPanel heads, ItemsControl rows)
    {
        var occupied = new List<Rect>();
        foreach (var text in Words(heads).Concat(Words(rows)))
        {
            Assert.DoesNotContain(text.TextLayout.TextLines, static line => line.HasCollapsed);
            Assert.True(text.TextLayout.Width <= text.Bounds.Width + 1, text.Text + " clips horizontally");
            Assert.True(text.TextLayout.Height <= text.Bounds.Height + 1, text.Text + " clips vertically");
            var bounds = InWindow(window, text);
            Assert.DoesNotContain(occupied, bounds.Intersects);
            occupied.Add(bounds);
        }

        foreach (var control in rows.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && (c is Button || c.Name == "RowLastRun" || c.Name == "RowStrip")))
        {
            var bounds = InWindow(window, control);
            Assert.DoesNotContain(occupied, other => bounds.Intersects(other) && !bounds.Contains(other));
        }
    }

    private static Rect InWindow(Window window, Control control)
    {
        var bounds = new Rect(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);
        Assert.True(bounds.Width > 0 && bounds.Height > 0 && new Rect(window.Bounds.Size).Contains(bounds), control.Name + " outside window");
        return bounds;
    }
}
