using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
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
        Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
        var name = (mixed ? "wf-bounds-mixed-" : "wf-bounds-manual-") + width.ToString(CultureInfo.InvariantCulture);
        Frame(window, name, string.Empty);

        var rows = Named<ItemsControl>(window, "WorkflowRows");
        var failed = rows.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "WorkflowRow" && b.DataContext is WorkflowRowViewModel model && model.Slug == "task-0");
        Assert.Contains(Words(failed), t => t.Text == "Active");
        Assert.Contains(Words(failed), t => t.Text == (mixed ? "Every day" : "By hand"));
        Assert.Contains(Words(Named<Control>(failed, "RowLastRun")), t => t.Text == "Failed 3m ago");

        var heads = Named<StackPanel>(window, "WorkflowColumns");
        Assert.Equal(width == 1728, Words(heads).Any(t => t.Text == "Next run"));
        CheckColumns(window, heads, rows, width, mixed, next);
        CheckBounds(window, heads, rows);
        var count = CheckControls(window, Named<StackPanel>(window, "WorkflowsRoot"));
        await RecordCapture(window, name, count);
    });

    private static void CheckColumns(Window window, StackPanel heads, ItemsControl rows, int width, bool mixed, DateTimeOffset next)
    {
        var gutter = InWindow(window, Named<TextBlock>(heads, "WorkflowIconGutter"));
        var name = InWindow(window, Words(heads).Single(t => t.Text == "Name"));
        Assert.Equal(24, gutter.Width);
        Assert.Equal(16, name.Left - gutter.Right);
        foreach (var row in rows.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "WorkflowRow"))
        {
            var icon = Named<Panel>(row, "WorkflowIcon");
            var cell = InWindow(window, icon);
            Assert.Equal(gutter.Left, cell.Left);
            Assert.Equal(gutter.Width, cell.Width);
            var glyph = InWindow(window, Assert.Single(Words(icon)));
            Assert.InRange(Math.Abs(glyph.Center.X - cell.Center.X), 0, 1);

            var model = Assert.IsType<WorkflowRowViewModel>(row.DataContext);
            Assert.Equal(name.Left, InWindow(window, Words(row).Single(t => t.Text == model.NameText)).Left);
            var expected = mixed && model.Slug == "task-0" ? next.ToString("H:mm", CultureInfo.InvariantCulture) : "Not scheduled";
            var value = InWindow(window, Words(row).Single(t => t.Text == expected));
            var column = InWindow(window, Words(heads).Single(t => t.Text == (width == 1000 ? "Trigger" : "Next run")));
            Assert.InRange(value.Left, column.Left, column.Right - value.Width);
            if (width == 1000)
            {
                var trigger = Named<Grid>(row, "WorkflowTrigger");
                Assert.Contains(Words(trigger), t => t.Text == expected);
                Assert.True(InWindow(window, Words(trigger).Single(t => t.Text == model.TriggerText)).Right < value.Left);
            }
            else
            {
                Assert.Equal(column.Left, value.Left);
            }
        }
    }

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
    }

    // Parent and child intentionally share pixels. Compare siblings, and check every clipping ancestor.
    private static int CheckControls(Window window, Control root)
    {
        var controls = root.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0 && c.Bounds.Height > 0);
        var count = 0;
        foreach (var siblings in controls.GroupBy(c => c.GetVisualParent()))
        {
            var occupied = new List<Rect>();
            foreach (var control in siblings)
            {
                var bounds = InWindow(window, control);
                foreach (var clip in control.GetVisualAncestors().OfType<Control>().Where(c => c.ClipToBounds))
                {
                    var viewport = new Rect(clip.TranslatePoint(default, window)!.Value, clip.Bounds.Size);
                    Assert.True(viewport.Contains(bounds), $"{control} clipped by {clip}");
                }

                // The strip and its empty-state label share a panel. Empty text paints nothing.
                if (control is not TextBlock text || !string.IsNullOrEmpty(text.Text))
                {
                    Assert.DoesNotContain(occupied, bounds.Intersects);
                    occupied.Add(bounds);
                }

                count++;
            }
        }

        return count;
    }

    private static async Task RecordCapture(Window window, string name, int count)
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("AW_UI_FRAMES"), "1", StringComparison.Ordinal))
        {
            return;
        }

        var path = Path.Combine(AppContext.BaseDirectory, "frames", name + ".png");
        var bytes = await File.ReadAllBytesAsync(path, Token);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var details = string.Create(CultureInfo.InvariantCulture, $"{name}.png | {RuntimeInformation.OSDescription} {RuntimeInformation.OSArchitecture} | Avalonia Headless | {window.ActualThemeVariant.Key} | {window.Bounds.Width}x{window.Bounds.Height} | {count} controls checked | SHA256 {hash}\n");
        await File.WriteAllTextAsync(path + ".txt", details, Token);
    }

    private static Rect InWindow(Window window, Control control)
    {
        var bounds = new Rect(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);
        Assert.True(bounds.Width > 0 && bounds.Height > 0 && new Rect(window.Bounds.Size).Contains(bounds), control.Name + " outside window");
        return bounds;
    }
}
