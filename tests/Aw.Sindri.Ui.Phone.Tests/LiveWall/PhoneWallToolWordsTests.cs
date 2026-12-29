using System.Globalization;
using Avalonia;
using Avalonia.Controls;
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

        PhoneTextScale.Apply(Application.Current!.Resources, Largest);
        Dispatcher.UIThread.RunJobs();
        await wall.Settle();

        Whole(wall, panes);
    });

    private static void Whole(WallScreen wall, int panes)
    {
        foreach (var tool in (string[])["Type", "Fit to phone"])
        {
            var buttons = wall.Buttons(tool);
            Assert.Equal(panes, buttons.Count);
            foreach (var button in buttons)
            {
                var word = Assert.Single(button.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible);
                var needs = new FormattedText(word.Text!, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(word.FontFamily, word.FontStyle, word.FontWeight), word.FontSize, Brushes.White).Width;
                Assert.True(word.Bounds.Width >= needs - 0.5, string.Create(CultureInfo.InvariantCulture, $"\"{word.Text}\" needs {needs} points at size {word.FontSize} and has {word.Bounds.Width}"));
            }
        }
    }
}
