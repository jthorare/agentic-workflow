using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Frames.Pages.Tests.Views;

/// <summary>
/// Headless Avalonia view checks for item sheet presentation (#3136): title-first header with id in tooltip and no
/// duplicate body title, first-frame preview without skeleton, product words in history, and no blank line under Blocked.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class ItemSheetPresentationFramesTests : FrameHost
{
    // #3136 point 4: the zero-size live region must not sit as a tall sibling between the Blocked heading and "Nothing was blocked".
    [Fact]
    public Task Blocked_section_has_no_empty_line_between_its_heading_and_nothing_blocked() => OnUi(async () =>
    {
        Server.SandboxDenialsAnswer = RouteAnswer.UiScenarios("sandbox-denials", "none");
        var (window, shell) = await Connected();
        shell.OpenItem(A.NewItem);
        await Until(window, () => shell.Item.HasItem && shell.Item.Blocked.IsShown);
        Settle(window);

        var blocked = Named<StackPanel>(window, "ItemBlocked");
        var live = Named<TextBlock>(window, "ItemBlockedAnnouncement");
        var heading = blocked.GetVisualDescendants().OfType<TextBlock>().First(t => string.Equals(t.Text, shell.Item.Blocked.Heading, StringComparison.Ordinal));
        var summary = Named<Border>(window, "ItemBlockedSummary");
        var headingBottom = Assert.NotNull(heading.TranslatePoint(new Point(0, heading.Bounds.Height), blocked));
        var summaryTop = Assert.NotNull(summary.TranslatePoint(default, blocked));

        Assert.Equal((0d, 0d, 0d), (live.Width, live.Height, live.Opacity));
        Assert.True(summaryTop.Y - headingBottom.Y <= 10d, "expected no empty line between Blocked heading and summary");
        window.Close();
    });

    // #3136 points 1, 3 & 6: opening an item the queue holds shows title + status on frame 1 (no skeleton), id in tooltip, no duplicate title, and product words in history.
    [Fact]
    public Task Item_sheet_leads_with_title_shows_first_frame_preview_and_renders_history_in_product_words() => OnUi(async () =>
    {
        var (window, shell) = await Connected();
        var gate = Server.ItemGates[A.NewItem] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            shell.OpenItem(A.NewItem);
            Settle(window);

            var header = Named<TextBlock>(window, "SheetSubjectText");
            Assert.Equal("Try the queue", header.Text);
            Assert.DoesNotContain("mono", header.Classes, StringComparer.Ordinal);
            Assert.Equal(A.NewItem, ToolTip.GetTip(header));
            Assert.Equal("Try the queue", AutomationProperties.GetName(Named<Border>(window, "SheetTitle")));
            Assert.False(Visible(window, "ItemSkeleton"));
            Assert.True(Visible(window, "ItemMeta"));
            Assert.Equal("New for 5m", Named<TextBlock>(window, "ItemStatusLine").Text);

            gate.SetResult();
            await Until(window, () => shell.Item.HasItem && shell.Item.Timeline.Count > 0);
            Settle(window);

            var sheet = Named<Border>(window, "Sheet");
            Assert.Equal(1, sheet.GetVisualDescendants().OfType<TextBlock>().Count(t => t.IsEffectivelyVisible && string.Equals(t.Text, "Try the queue", StringComparison.Ordinal)));
            var timeline = Named<ItemsControl>(window, "TimelineList");
            string[] texts = [.. timeline.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty)];
            Assert.Contains("Created by you", texts, StringComparer.Ordinal);
            Assert.DoesNotContain("item.created", texts, StringComparer.Ordinal);
            Assert.DoesNotContain("human:cli", texts, StringComparer.Ordinal);

            header.Text = string.Join(' ', Enumerable.Repeat("a long item title", 12));
            Settle(window);
            Assert.True(header.TextLayout.TextLines.Count > 1, "a long title wraps instead of being cut");
        }
        finally
        {
            _ = gate.TrySetResult();
            window.Close();
        }
    });
}
