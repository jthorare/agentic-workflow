using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>Work > Linear with 320 assigned issues among 361 updates, including issues outside the loaded page.</summary>
[Lane(TestLane.Integration)]
public sealed class LinearUpdateLayoutTests : FrameHost
{
    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task Expanded_updates_keep_related_fields_together_and_scope_in_view(int width) => OnUi(async () =>
    {
        Server.LinearSinceAnswer = new RouteAnswer(HttpStatusCode.OK, Updates());
        var (window, shell) = await Connected(width: width, height: 960);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        shell.GoTo(PageId.Work);
        shell.Linear.Choose(linear: true);
        await Until(window, () => Visible(window, "LinearSinceGroupToggle") && window.GetVisualDescendants().OfType<Border>().Any(b => b.Name == "LinearSinceRowProject" && b.IsEffectivelyVisible));
        Named<Button>(window, "LinearSinceGroupToggle").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        var rows = window.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "LinearSinceRowOpen").ToList();
        var first = rows[0].Focus();
        Settle(window);
        Frame(window, width.ToString(CultureInfo.InvariantCulture), "linear-updates-");

        Assert.True(first);
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, keySymbol: null);
        Settle(window);
        Assert.True(rows[1].IsFocused);
        CheckShortRow(rows[0]);
        CheckFields(rows[1]);
        Assert.False(Visible(rows[2], "LinearSinceRowState"));
        CheckFields(rows[2]);
        Assert.True(Visible(rows[3], "LinearSinceRowProject"));
        CheckFields(rows[3]);
        CheckScope(window, rows[199]);
    });

    private static Rect Box(Control child, Control parent) =>
        new(child.TranslatePoint(default, parent) ?? throw new InvalidOperationException("Detached control"), child.Bounds.Size);

    private static void CheckShortRow(Button row)
    {
        var key = Box(row.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "APP-1"), row);
        var title = Box(Named<TextBlock>(row, "LinearSinceRowTitle"), row);
        var state = Box(Named<Border>(row, "LinearSinceRowState"), row);
        var time = Box(Named<TextBlock>(row, "LinearSinceRowTime"), row);
        Assert.InRange(key.Center.Y, title.Top, title.Bottom);
        Assert.False(key.Intersects(title));
        // No empty priority, project or avatar slots between the transition and its time.
        Assert.InRange(time.Left - state.Right, 0, 96);
        Assert.InRange(state.Left - title.Left, 0, 640);
        CheckFields(row);
    }

    private static void CheckFields(Button row)
    {
        var title = Box(Named<TextBlock>(row, "LinearSinceRowTitle"), row);
        var time = Box(Named<TextBlock>(row, "LinearSinceRowTime"), row);
        Assert.True(title.Width > 0 && time.Width > 0 && time.Right <= row.Bounds.Width + 1);
        Assert.False(title.Intersects(time));
        if (Visible(row, "LinearSinceRowState"))
        {
            var state = Box(Named<Border>(row, "LinearSinceRowState"), row);
            Assert.False(title.Intersects(state));
            Assert.False(time.Intersects(state));
        }
    }

    private static void CheckScope(Window window, Button target)
    {
        Assert.True(target.Focus());
        target.BringIntoView();
        Settle(window);
        var group = Named<Border>(window, "LinearSinceGroupHeader");
        var heading = Named<TextBlock>(window, "LinearStripHeading");
        var mark = Named<Button>(window, "LinearStripMarkAllSeen");
        Assert.Contains("361", heading.Text, StringComparison.Ordinal);
        Assert.Contains(group.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Assigned to you");
        foreach (var control in new Control[] { target, group, heading, mark })
        {
            var box = Box(control, window);
            Assert.True(control.IsEffectivelyVisible && box.Top >= 0 && box.Bottom <= window.Bounds.Height + 1, control.Name);
        }
    }

    private static string Updates()
    {
        var changes = new JsonArray();
        for (var i = 1; i <= 361; i++)
        {
            // ENG-12 is in the synthetic issue list, so it also has priority and project chips.
            var key = i == 4 ? "ENG-12" : "APP-" + i.ToString(CultureInfo.InvariantCulture);
            var title = (i % 5) switch
            {
                1 => "Refresh search results",
                2 => "Keep the draft export available while the background worker retries the interrupted download on a slow connection",
                3 => "Remember the selected folder",
                4 => "Retry budget for the sync worker",
                _ => "Show pending uploads",
            };
            changes.Add(Change(key, title, i <= 320 ? "assigned" : "mentioned"));
            if (i <= 320 && i % 5 != 3)
            {
                changes.Add(Change(key, title, "state"));
            }
        }

        return new JsonObject { ["marker"] = "lin_08de48c5e9b68800", ["count"] = changes.Count, ["items"] = changes }.ToJsonString();
    }

    private static JsonObject Change(string key, string title, string kind) => new()
    {
        ["kind"] = kind,
        ["key"] = key,
        ["title"] = title,
        ["actor"] = null,
        ["at"] = "2025-12-31T23:00:00Z",
        ["from"] = kind == "state" ? "Todo" : null,
        ["to"] = kind == "state" ? "In Review" : null,
    };
}
