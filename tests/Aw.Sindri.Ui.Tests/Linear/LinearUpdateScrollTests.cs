using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Automation;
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
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>Scroll within the expanded group without losing the card-wide action or the current group.</summary>
[Lane(TestLane.Integration)]
public sealed class LinearUpdateScrollTests : FrameHost
{
    [Theory]
    [InlineData(1000)]
    [InlineData(1728)]
    public Task The_group_scrolls_from_first_to_last_and_mark_all_clears_both_groups(int width) => OnUi(async () =>
    {
        var (window, shell) = await Expanded(width, height: 960, count: 361);

        var group = Named<Border>(window, "LinearSinceGroupHeader");
        var mark = Named<Button>(window, "LinearStripMarkAllSeen");
        var heading = Named<TextBlock>(window, "LinearStripHeading");
        var first = Named<Button>(window, "LinearSinceRowOpen");
        var scroll = first.FindAncestorOfType<ScrollViewer>() ?? throw new InvalidOperationException("No scroll viewport");
        var titles = scroll.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "LinearSinceRowTitle").ToList();
        Assert.Equal(320, titles.Count);
        CheckTitleAndFrame(window, titles[0], titles[1], width);
        Assert.Equal("Since you last looked, 361 items", heading.Text);
        Assert.Equal("Mark all seen", mark.Content);
        Assert.Contains(group.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Assigned to you");
        Assert.Contains(group.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "320");
        Assert.Equal(2, shell.Linear.StripGroups.Count);
        ScrollThrough(window, scroll, group, heading, mark);
        AssertVisible(titles[^1], scroll);

        var action = BoundsInWindow(mark, window).Center;
        window.MouseDown(action, MouseButton.Left);
        window.MouseUp(action, MouseButton.Left);
        await Until(window, () => shell.Linear.NewCount == 0);
        Assert.Empty(shell.Linear.StripGroups);
    });

    [Fact]
    public Task Keyboard_focus_stays_inside_both_viewports_at_minimum_window_height() => OnUi(async () =>
    {
        var (window, _) = await Expanded(width: 1000, height: 600, count: 20);
        var page = Named<ScrollViewer>(window, "LinearScroll");
        var group = Named<Border>(window, "LinearSinceGroupHeader");
        var heading = Named<TextBlock>(window, "LinearStripHeading");
        var scope = Named<TextBlock>(window, "LinearStripScope");
        var mark = Named<Button>(window, "LinearStripMarkAllSeen");
        var rows = page.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "LinearSinceRowOpen").ToList();
        var scroll = rows[0].FindAncestorOfType<ScrollViewer>() ?? throw new InvalidOperationException("No updates viewport");
        Assert.Equal(20, rows.Count);
        foreach (var row in new[] { rows[0], rows[^1], rows[0] })
        {
            Assert.True(row.Focus(NavigationMethod.Tab));
            Settle(window);
            AssertVisible(heading, page);
            AssertVisible(scope, page);
            AssertVisible(mark, page);
            AssertVisible(group, page);
            AssertVisible(row, scroll);
            AssertVisible(row, page);
        }
    });

    private async Task<(Window Window, ShellViewModel Shell)> Expanded(int width, int height, int count)
    {
        Server.LinearSinceAnswer = new RouteAnswer(HttpStatusCode.OK, Updates(count));
        var (window, shell) = await Connected(width: width, height: height);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        shell.GoTo(PageId.Work);
        shell.Linear.Choose(linear: true);
        await Until(window, () => Visible(window, "LinearSinceGroupToggle"));
        Named<Button>(window, "LinearSinceGroupToggle").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        return (window, shell);
    }

    private static void CheckTitleAndFrame(Window window, TextBlock title, TextBlock shortTitle, int width)
    {
        Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
        Assert.Equal("Save draft", shortTitle.Text);
        Assert.False(Assert.Single(shortTitle.TextLayout.TextLines).HasCollapsed);
        Assert.True(shortTitle.TextLayout.Height <= shortTitle.Bounds.Height + 1);
        Assert.True(title.TextLayout.Height <= title.Bounds.Height + 1);
        if (string.Equals(Environment.GetEnvironmentVariable("AW_UI_FRAMES"), "1", StringComparison.Ordinal))
        {
            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Missing rendered frame");
            Assert.Equal(new PixelSize(width, 960), frame.PixelSize);
            Assert.False(title.TextLayout.TextLines.Any(line => line.HasCollapsed), "The long title was trimmed");
            Assert.Equal(2, title.TextLayout.TextLines.Count);
            Assert.True(title.TextLayout.Width <= title.Bounds.Width + 1);
        }
    }

    private static void ScrollThrough(Window window, ScrollViewer scroll, Border group, TextBlock heading, Button mark)
    {
        var scope = Named<TextBlock>(window, "LinearStripScope");
        var count = group.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "320");
        var end = scroll.Extent.Height - scroll.Viewport.Height;
        Assert.True(end > scroll.Viewport.Height);
        var page = scroll.FindAncestorOfType<ScrollViewer>() ?? throw new InvalidOperationException("No page viewport");
        var initial = page.Offset;
        var pointer = BoundsInWindow(scroll, window).Center;
        foreach (var offset in new[] { 0, end / 4, end / 2, end * 3 / 4, end })
        {
            scroll.Offset = new Vector(0, offset);
            Settle(window);
            Assert.InRange(Math.Abs(scroll.Offset.Y - offset), 0, 1);
            if (offset < end)
            {
                window.MouseWheel(pointer, new Vector(0, -1));
                Settle(window);
                Assert.True(scroll.Offset.Y > offset, "The wheel should scroll the group");
            }

            Assert.Equal(initial, page.Offset);
            Assert.All(new Control[] { heading, scope, mark, group, count }, control => AssertVisible(control, window));
            Assert.Equal("All groups · 361 items", scope.Text);
            Assert.Equal(scope.Text, AutomationProperties.GetHelpText(mark));
            Assert.Equal("320", count.Text);
            var label = BoundsInWindow(scope, window);
            var action = BoundsInWindow(mark, window);
            Assert.InRange(action.Left - label.Right, 0, 16);
            Assert.InRange(label.Center.Y, action.Top, action.Bottom);
            Assert.True(action.Bottom <= BoundsInWindow(group, window).Top);
            Assert.True(BoundsInWindow(group, window).Bottom <= BoundsInWindow(scroll, window).Top);
        }
    }

    private static Rect BoundsInWindow(Control control, Window window) =>
        new(control.TranslatePoint(default, window) ?? throw new InvalidOperationException("Detached control"), control.Bounds.Size);

    private static void AssertVisible(Control control, Control viewport)
    {
        var top = control.TranslatePoint(default, viewport) ?? throw new InvalidOperationException("Detached control");
        Assert.True(control.IsEffectivelyVisible && top.Y >= 0 && top.Y + control.Bounds.Height <= viewport.Bounds.Height + 1, control.Name);
    }

    private static string Updates(int count)
    {
        var items = new JsonArray();
        for (var i = 1; i <= count; i++)
        {
            items.Add(new JsonObject
            {
                ["kind"] = i <= 320 ? "assigned" : "mentioned",
                ["key"] = "APP-" + i.ToString(CultureInfo.InvariantCulture),
                ["title"] = i == 1 ? "Keep the draft export available while the background worker retries the interrupted download on a slow connection" : "Save draft",
                ["actor"] = null,
                ["at"] = "2025-12-31T23:00:00Z",
                ["from"] = null,
                ["to"] = null,
            });
        }

        return new JsonObject { ["marker"] = "lin_08de48c5e9b68800", ["count"] = items.Count, ["items"] = items }.ToJsonString();
    }
}
