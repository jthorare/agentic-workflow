using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>"Type" and "Fit" beside Chat on a Wall pane: each word gets the width it needs, on the closed Duo and on both open panes.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneWallToolWordsTests
{
    private const double Largest = 53d / 17;

    // why: at the largest text from the start, the chat button and the name leave both words their room, on the narrowest pane too
    [Theory]
    [InlineData(381, 1)]
    [InlineData(866, 2)]
    public Task No_word_of_a_tool_is_cut(int width, int panes) => WallScreen.OnUi(Largest, async () =>
    {
        using var wall = await WallScreen.Show(40, width);

        Whole(wall, panes);
    });

    // why: the phone can say its text size after the wall is up, and the buttons must be measured again
    [Theory]
    [InlineData(381, 1)]
    [InlineData(866, 2)]
    public Task No_word_of_a_tool_is_cut_when_the_text_size_comes_late(int width, int panes) => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(40, width);

        Grow(wall);
        PhoneTextScale.Apply(Application.Current!.Resources, Largest);
        Dispatcher.UIThread.RunJobs();
        await wall.Settle();

        Whole(wall, panes);
    });

    // why: a computer that reconnects hides "Type" and shows it again, and the title above the wall can grow in that pass
    [Theory]
    [InlineData(381, 1)]
    [InlineData(866, 2)]
    public Task No_word_of_a_tool_is_cut_when_a_tool_comes_back(int width, int panes) => WallScreen.OnUi(Largest, async () =>
    {
        using var wall = await WallScreen.Show(40, width);
        var types = wall.Buttons("Type");
        foreach (var type in types)
        {
            type.IsVisible = false;
        }

        await wall.Settle();

        Grow(wall);
        foreach (var type in types)
        {
            type.IsVisible = true;
        }

        await wall.Settle();

        Whole(wall, panes);
    });

    // why: a key that touches the line above its pane reads as part of that line; 2 of this is the line itself
    [Theory]
    [InlineData(381)]
    [InlineData(866)]
    public Task No_tool_touches_the_line_above_its_pane(int width) => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(40, width);

        foreach (var button in wall.Buttons("Type").Concat(wall.Buttons("Fit to phone")))
        {
            var pane = button.GetVisualAncestors().OfType<Border>().First(static b => b.Classes.Contains("pane"));
            var room = wall.Area(button).Top - wall.Area(pane).Top;
            Assert.True(room >= 5.5, string.Create(CultureInfo.InvariantCulture, $"a tool stands {room} under the pane's top"));
        }
    });

    // why: the title above the wall grows in the same pass, so a pane's row is offered a new height and keeps its own place
    private static void Grow(WallScreen wall) => ((Layoutable)wall.Window.Content!).Margin = new Thickness(0, 71, 0, 0);

    private static void Whole(WallScreen wall, int panes)
    {
        foreach (var tool in (string[])["Type", "Fit to phone"])
        {
            var buttons = wall.Buttons(tool);
            Assert.Equal(panes, buttons.Count);
            foreach (var button in buttons)
            {
                Assert.True(wall.Area(button).Right <= wall.Window.Width, "a tool runs off the pane");
                var word = Assert.Single(button.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible);
                var needs = new FormattedText(word.Text!, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(word.FontFamily, word.FontStyle, word.FontWeight), word.FontSize, Brushes.White).Width;
                Assert.True(word.Bounds.Width >= needs - 0.5, string.Create(CultureInfo.InvariantCulture, $"\"{word.Text}\" needs {needs} points at size {word.FontSize} and has {word.Bounds.Width}"));
            }
        }
    }
}
