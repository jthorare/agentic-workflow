using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The live filter shows a Clear button beside the box and clears on Escape without closing an open card.</summary>
public sealed partial class BoardTopLineViewTests
{
    [Fact]
    public Task The_clear_button_shows_beside_a_typed_filter_and_clears_and_focuses_the_box() => OnBoard((window, hub) =>
    {
        var box = Named<TextBox>(window, "BoardFilterBox");
        var clear = Named<Button>(window, "BoardFilterClear");
        var strip = Named<Border>(window, "BoardStrip");

        Assert.False(clear.IsEffectivelyVisible);
        Assert.Equal(("Clear", "Clear the filter"), (clear.Content as string, AutomationProperties.GetName(clear)));

        box.Text = "zzz";
        Settle(window);

        Assert.True(clear.IsEffectivelyVisible);
        AssertInside(clear, strip);
        Assert.True(
            box.TranslatePoint(new Point(box.Bounds.Width, 0), strip)!.Value.X
                <= clear.TranslatePoint(default, strip)!.Value.X + 0.5,
            "Clear sits to the right of the filter box");

        clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.True(string.IsNullOrEmpty(box.Text));
        Assert.Equal(string.Empty, hub.FilterQuery);
        Assert.True(box.IsFocused);
        Assert.False(clear.IsEffectivelyVisible);
        return Task.CompletedTask;
    }, width: 1400, BoardTopLineSamples.Three);

    [Fact]
    public Task Escape_in_a_typed_filter_clears_it_without_closing_an_open_card_and_a_second_Escape_closes_the_card() => OnBoard((window, hub) =>
    {
        var box = Named<TextBox>(window, "BoardFilterBox");
        hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).First());
        box.Text = "zzz";
        Assert.True(box.Focus());
        Settle(window);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Settle(window);

        Assert.True(string.IsNullOrEmpty(box.Text));
        Assert.Equal(string.Empty, hub.FilterQuery);
        Assert.True(hub.HasSelectedCard);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Settle(window);

        Assert.False(hub.HasSelectedCard);
        return Task.CompletedTask;
    }, width: 1400, BoardTopLineSamples.Three);
}
