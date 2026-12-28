using System.Globalization;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Theme;

/// <summary>
/// #6112: a state chip is its word on a 14 % tint of the state's colour. In the light look the word holds 4.5:1 on that
/// tint over the canvas and the surfaces at rest or lifted (Surface3). The exception is a pressed row
/// (Brush.Clickable.Pressed): there a chip is under 4.5:1 while the button is held, and this does not check it.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LightStateChipContrastTests
{
    private const string Reference = "{StaticResource Color.";

    private static readonly TokenFile _light = TokenFile.Load("Tokens.Light.axaml");

    public static TheoryData<string, string> Chips()
    {
        var data = new TheoryData<string, string>();
        foreach (var state in (string[])["Ok", "Running", "Attention", "Error"])
        {
            foreach (var surface in (string[])["Canvas", "Surface1", "Surface2", "Surface3"])
            {
                data.Add(state, surface);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Chips))]
    public void Light_chip_word_holds_text_contrast_on_its_tint(string state, string surface)
    {
        var word = Colour("Brush.Status." + state + ".Fg");
        var tint = Tint("Brush.Status." + state + ".Bg");

        var ratio = Wcag.Contrast(word, Wcag.Over(tint, _light.Color(surface)));

        Assert.True(ratio >= 4.5, string.Create(CultureInfo.InvariantCulture, $"light {state} chip on {surface} is {ratio:F2}:1"));
    }

    private static string Colour(string brush)
    {
        var value = _light.Resources[brush].Attribute("Color")?.Value.Trim() ?? string.Empty;
        return _light.Color(value[Reference.Length..^1]);
    }

    // The brush's colour at its Opacity, as #aarrggbb.
    private static string Tint(string brush)
    {
        var opacity = double.Parse(_light.Resources[brush].Attribute("Opacity")?.Value ?? "1", CultureInfo.InvariantCulture);
        var alpha = (int)Math.Round(opacity * 255, MidpointRounding.AwayFromZero);
        return string.Create(CultureInfo.InvariantCulture, $"#{alpha:x2}{Colour(brush)[1..]}");
    }
}
