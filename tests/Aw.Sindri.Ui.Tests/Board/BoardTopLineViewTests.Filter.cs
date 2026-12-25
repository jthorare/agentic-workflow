using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 6689: a line too narrow for the filter box still leads to it, through the "..." menu.</summary>
public sealed partial class BoardTopLineViewTests
{
    [Fact]
    public Task The_menu_brings_the_filter_box_back_to_a_narrow_line_while_a_card_asks()
    {
        var asking = BoardTopLineSamples.Board(
            BoardTopLineSamples.Asking("crd_a", "Show the sync queue on the status page so that people see what still waits", 30, "100 rows or 1000 rows?"));
        return OnBoard((window, hub) =>
        {
            var box = Named<TextBox>(window, "BoardFilterBox");
            var menu = Named<Button>(window, "BoardMenuButton");
            Assert.False(box.IsEffectivelyVisible, "the narrow line has no room for the box");
            var entry = Assert.IsType<MenuFlyout>(menu.Flyout).Items.OfType<MenuItem>().First();
            Assert.Equal(Labels.BoardTopMenuFilter, entry.Header);

            entry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Settle(window);

            Assert.True(box.IsEffectivelyVisible && box.IsFocused, "the box is there to type in");
            var strip = Named<Border>(window, "BoardStrip");
            AssertInside(box, strip);
            AssertInside(menu, strip);

            _ = menu.Focus();
            Settle(window);
            Assert.True(box.IsEffectivelyVisible, "leaving the box moves nothing, so a press on the line lands");
            window.Width = 990;
            Settle(window);
            Assert.False(box.IsEffectivelyVisible, "an empty box goes at the next refit");

            entry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Settle(window);
            box.Text = "sync";
            _ = menu.Focus();
            Settle(window);
            Assert.True(box.IsEffectivelyVisible, "a typed filter stays in sight");
            Assert.Equal("sync", hub.FilterQuery);
            return Task.CompletedTask;
        }, width: 1000, asking, asking with { Board = asking.Board with { Id = "brd_other", Name = "Other" } });
    }
}
