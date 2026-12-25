using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Tests.Theme;

/// <summary>#6112: what an agent prints in the live pane can be read in both looks.</summary>
[Lane(TestLane.Unit)]
public sealed class TerminalContrastTests
{
    [Theory]
    [InlineData("Tokens.axaml")]
    [InlineData("Tokens.Light.axaml")]
    public void The_default_ink_and_the_ansi_colours_can_be_read_on_the_terminal_canvas(string file)
    {
        var tokens = TokenFile.Load(file);
        var canvas = tokens.Color("Terminal.Canvas");

        Assert.True(tokens.Contrast("Terminal.Ink", "Terminal.Canvas") >= 4.5, "the default text");
        foreach (var slot in Enumerable.Range(1, 15))   // slot 0 is black: it is there to be a background
        {
            var color = TerminalPalette.Resolve(TerminalColor.Indexed(slot))!.Value;
            var hex = string.Create(CultureInfo.InvariantCulture, $"#{color.R:x2}{color.G:x2}{color.B:x2}");
            var least = slot is 2 or 3 or 7 or 10 or 11 or 15 ? 4.5 : 3.0;   // green, yellow and white carry words
            Assert.True(Wcag.Contrast(hex, canvas) >= least, string.Create(CultureInfo.InvariantCulture, $"ANSI {slot} {hex} on {canvas}"));
        }
    }
}
