using System.Globalization;
using System.Xml.Linq;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Theme;

/// <summary>
/// #6112: places of the desktop app that were under their contrast minimum in one of the two looks, checked in both.
/// The waiting chip's outline is its whole shape (it has no fill), so it holds 3:1 on every surface. The word of the
/// primary action under the pointer holds 4.5:1 on its hover fill.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class DesktopLightLookTests
{
    private const string Reference = "{StaticResource Color.";
    private const string BrushReference = "{DynamicResource Brush.";

    public static TheoryData<string, string> WaitingOutlines()
    {
        var data = new TheoryData<string, string>();
        foreach (var tokens in (string[])["Tokens.axaml", "Tokens.Light.axaml"])
        {
            foreach (var surface in (string[])["Canvas", "Surface1", "Surface2", "Surface3", "Surface4"])
            {
                data.Add(tokens, surface);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(WaitingOutlines))]
    public void The_waiting_chip_outline_holds_mark_contrast(string tokens, string surface)
    {
        var file = TokenFile.Load(tokens);
        var brush = file.Resources["Brush.Status.Waiting.Border"];
        var colour = file.Color(brush.Attribute("Color")!.Value.Trim()[Reference.Length..^1]); // why: the outline is a brush over a Color token
        var alpha = (int)Math.Round(double.Parse(brush.Attribute("Opacity")!.Value, CultureInfo.InvariantCulture) * 255, MidpointRounding.AwayFromZero); // why: it is drawn at an opacity

        var ratio = Wcag.Contrast(string.Create(CultureInfo.InvariantCulture, $"#{alpha:x2}{colour[1..]}"), file.Color(surface));

        Assert.True(ratio >= 3.0, string.Create(CultureInfo.InvariantCulture, $"{tokens}: the waiting outline on {surface} is {ratio:F2}:1"));
    }

    [Theory]
    [InlineData("Tokens.axaml")]
    [InlineData("Tokens.Light.axaml")]
    public void The_primary_action_under_the_pointer_holds_text_contrast(string tokens)
    {
        var file = TokenFile.Load(tokens);
        var fill = XDocument.Load(Path.Combine(UiSource.Library, "Views", "NeedsYou", "NeedsYouStyles.axaml"))
            .Descendants()
            .Single(e => string.Equals(e.Attribute("Selector")?.Value, "Button.bar-button.primary:pointerover /template/ ContentPresenter#PART_ContentPresenter", StringComparison.Ordinal))
            .Elements()
            .Single(e => string.Equals(e.Attribute("Property")?.Value, "Background", StringComparison.Ordinal))
            .Attribute("Value")!.Value; // why: the setter found on the line above has a value

        var ratio = file.Contrast("OnPrimary", fill[BrushReference.Length..^1]);

        Assert.True(ratio >= 4.5, string.Create(CultureInfo.InvariantCulture, $"{tokens}: OnPrimary on {fill} is {ratio:F2}:1"));
    }
}
