using System.Globalization;
using System.Xml.Linq;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Theme;

/// <summary>#6112: Theme/Tokens.Light.axaml and Theme/FluentOverrides.Light.axaml provide a complete, WCAG AA light palette beside the unchanged dark tokens.</summary>
[Lane(TestLane.Unit)]
public sealed class LightThemeTokenTests
{
    private const double TextAa = 4.5;
    private const double NonText = 3.0;

    private static readonly TokenFile _dark = TokenFile.Load();
    private static readonly Lazy<TokenFile> _light = new(static () => TokenFile.Load("Tokens.Light.axaml"));
    private static readonly XDocument _overrides = XDocument.Load(Path.Combine(UiSource.Theme, "FluentOverrides.axaml"));

    private static readonly (string Foreground, double Minimum, string[] Backgrounds)[] _pairs =
    [
        ("Ink", TextAa, ["Canvas", "Surface1", "Surface2", "ErrorSoft", "AttentionSoft.Hover", "AttentionSoft.Pressed", "AttentionFill"]),
        ("InkMuted", TextAa, ["Canvas", "Surface1", "Surface2", "Surface3", "PrimarySoft"]),
        ("InkSubtle", TextAa, ["Canvas", "Surface1", "Surface2", "Surface3", "PrimarySoft", "ErrorSoft"]),
        ("PrimaryHover", TextAa, ["Canvas", "PrimarySoft"]),
        ("PrimaryHover", NonText, ["Surface1", "Surface2", "Surface3"]),
        ("Primary", NonText, ["Canvas", "Surface1"]),
        ("OnPrimary", TextAa, ["Primary", "PrimaryHoverFill", "PrimaryPressed", "ErrorFill", "ErrorFillHover", "ErrorFillPressed"]),
        ("Link", TextAa, ["Surface1", "Surface2", "Surface3"]),
        ("Error", TextAa, ["Canvas", "Surface1", "Surface2", "ErrorSoft"]),
        ("Success", TextAa, ["Canvas", "Surface1", "Surface2", "SuccessSoft"]),
        ("Attention", TextAa, ["Canvas", "Surface1", "Surface2", "AttentionSoft"]),
        ("Wire", NonText, ["Canvas", "Surface1", "Surface2"]),
        ("WireHi", NonText, ["Canvas", "Surface1"]),
        ("RingAnchor", NonText, ["Canvas", "Surface1"]),
        ("Violet", TextAa, ["VioletSoft", "Surface1", "Surface2"]),
        ("Outline", NonText, ["Canvas", "Surface1", "Surface2", "Surface3", "Surface4"]),
    ];

    private static TokenFile Light => _light.Value;

    public static TheoryData<string, string, double> LightPairs()
    {
        var data = new TheoryData<string, string, double>();
        foreach (var (foreground, minimum, backgrounds) in _pairs)
        {
            foreach (var background in backgrounds)
            {
                data.Add(foreground, background, minimum);
            }
        }

        return data;
    }

    [Fact]
    public void Light_tokens_declare_every_colour_brush_and_shadow_from_the_dark_tokens()
    {
        var darkKeys = _dark.Resources.Keys
            .Where(static k => k.StartsWith("Color.", StringComparison.Ordinal) || k.StartsWith("Brush.", StringComparison.Ordinal) || string.Equals(k, "Shadow.Float", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);
        var lightKeys = Light.Resources.Keys.Order(StringComparer.Ordinal);

        Assert.Equal(darkKeys, lightKeys, StringComparer.Ordinal);
    }

    [Fact]
    public void Light_canvas_is_bright_and_light_ink_is_dark()
    {
        Assert.True(Light.Luminance("Canvas") > 0.85, "light canvas must be bright");
        Assert.True(Light.Luminance("Ink") < 0.05, "light ink must be dark");
        Assert.NotEqual(_dark.Color("Canvas"), Light.Color("Canvas"), StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [MemberData(nameof(LightPairs))]
    public void Each_light_pair_meets_its_wcag_minimum(string foreground, string background, double minimum)
    {
        var ratio = Light.Contrast(foreground, background);

        Assert.True(ratio >= minimum, string.Create(CultureInfo.InvariantCulture, $"light {foreground} on {background} is {ratio:F2}:1, below {minimum}"));
    }

    [Fact]
    public void Light_clickable_surfaces_and_areas_meet_their_contrast_rules()
    {
        var hover = BrushColor("Clickable.Hover");
        var rest = BrushColor("Clickable.Rest");
        var lift = BrushColor("Clickable.Lift");
        var pressed = BrushColor("Clickable.Pressed");

        Assert.Matches("^#[0-9a-f]{6}$", hover);
        Assert.Equal("#00" + hover[1..], rest);
        Assert.True(Wcag.Contrast(pressed, hover) >= 1.2, "pressed must step 1.2:1 over hover");
        Assert.True(Wcag.Contrast(pressed, lift) >= 1.1, "pressed must step 1.1:1 over lift");
        Assert.True(Wcag.Contrast(Light.Color("Outline"), pressed) >= NonText, "outline on pressed must hold 3:1");
        Assert.True(Wcag.Contrast(Light.Color("PrimaryHover"), pressed) >= NonText, "selected bar on pressed must hold 3:1");
        Assert.True(Wcag.Contrast(Light.Color("InkSubtle"), hover) >= TextAa, "InkSubtle on hover must hold 4.5:1");
        Assert.True(Wcag.Contrast(Light.Color("InkSubtle"), lift) >= TextAa, "InkSubtle on lift must hold 4.5:1");
        Assert.True(Light.Contrast("Hairline", "Canvas") < NonText, "light hairline stays decorative");
        Assert.True(Light.Contrast("HairlineStrong", "Canvas") < NonText, "light strong hairline stays decorative");
        Assert.True(Light.Contrast("InkTertiary", "Surface1") < TextAa, "light InkTertiary stays disabled-only");

        foreach (var area in (string[])["Area1", "Area2", "Area3", "Area4", "Area5", "Area6"])
        {
            Assert.True(Light.Contrast(area, "Canvas") >= NonText, $"light {area} on Canvas");
            Assert.True(Light.Contrast(area, "Surface1") >= NonText, $"light {area} on Surface1");
        }
    }

    [Theory]
    [MemberData(nameof(FluentOverrideTests.Palette), MemberType = typeof(FluentOverrideTests))]
    public void Each_light_Fluent_palette_entry_is_its_light_token(string entry, string token)
    {
        var light = _overrides.Descendants().Single(static e => string.Equals(e.Name.LocalName, "ColorPaletteResources", StringComparison.Ordinal) && e.Attributes().Any(static a => string.Equals(a.Name.LocalName, "Key", StringComparison.Ordinal) && string.Equals(a.Value, "Light", StringComparison.Ordinal)));

        Assert.Equal(Light.Color(token), light.Attribute(entry)?.Value.ToLowerInvariant());
    }

    [Theory]
    [InlineData("ButtonBackground", "Surface1")]
    [InlineData("ButtonBorderBrush", "Hairline")]
    [InlineData("ButtonForeground", "Ink")]
    [InlineData("ButtonBackgroundPointerOver", "Surface2")]
    [InlineData("ButtonBorderBrushPointerOver", "HairlineStrong")]
    [InlineData("ButtonForegroundPointerOver", "Ink")]
    [InlineData("ButtonForegroundPressed", "Ink")]
    [InlineData("ButtonForegroundDisabled", "InkTertiary")]
    [InlineData("AccentButtonBackground", "Primary")]
    [InlineData("AccentButtonBackgroundPointerOver", "PrimaryHoverFill")]
    [InlineData("AccentButtonBackgroundPressed", "PrimaryPressed")]
    [InlineData("AccentButtonForeground", "OnPrimary")]
    [InlineData("AccentButtonForegroundPointerOver", "OnPrimary")]
    [InlineData("AccentButtonForegroundPressed", "OnPrimary")]
    [InlineData("ToolTipBackground", "Surface3")]
    [InlineData("ToolTipBorderBrush", "Hairline")]
    [InlineData("ToolTipForeground", "Ink")]
    [InlineData("ComboBoxBackground", "Surface1")]
    [InlineData("ComboBoxBackgroundPointerOver", "Surface2")]
    [InlineData("ComboBoxBackgroundUnfocused", "Surface1")]
    [InlineData("ComboBoxBackgroundBorderBrushFocused", "HairlineStrong")]
    [InlineData("ComboBoxForegroundFocused", "Ink")]
    [InlineData("ComboBoxForegroundFocusedPressed", "Ink")]
    [InlineData("ComboBoxPlaceHolderForegroundFocusedPressed", "InkMuted")]
    [InlineData("ComboBoxDropDownGlyphForegroundFocused", "Ink")]
    [InlineData("ComboBoxDropDownGlyphForegroundFocusedPressed", "Ink")]
    public void Each_light_Fluent_brush_override_is_its_light_token(string key, string token)
    {
        var lightOverrides = TokenFile.Load("FluentOverrides.Light.axaml");

        Assert.Equal(Light.Color(token), lightOverrides.Resources[key].Attribute("Color")?.Value.Trim().ToLowerInvariant());
    }

    [Theory]
    [InlineData("ButtonBackgroundPressed")]
    [InlineData("ComboBoxBackgroundPressed")]
    public void Light_Fluent_pressed_backgrounds_match_the_light_clickable_token(string key)
    {
        var lightOverrides = TokenFile.Load("FluentOverrides.Light.axaml");

        Assert.Equal(BrushColor("Clickable.Pressed"), lightOverrides.Resources[key].Attribute("Color")?.Value.Trim().ToLowerInvariant());
    }

    [Fact]
    public void SindriApp_keeps_Dark_as_default_and_merges_Light_tokens_as_a_theme_variant()
    {
        var app = XDocument.Load(Path.Combine(UiSource.Library, "Views", "SindriApp.axaml"));

        Assert.Equal("Dark", app.Root?.Attribute("RequestedThemeVariant")?.Value);
        var lightInclude = app.Descendants().SingleOrDefault(static e => string.Equals(e.Name.LocalName, "ResourceInclude", StringComparison.Ordinal) && (e.Attribute("Source")?.Value.EndsWith("/Theme/Tokens.Light.axaml", StringComparison.Ordinal) ?? false));
        Assert.NotNull(lightInclude);
        Assert.Contains(lightInclude.Ancestors(), static a => string.Equals(a.Name.LocalName, "ResourceDictionary.ThemeDictionaries", StringComparison.Ordinal));
    }

    private static string BrushColor(string name)
    {
        var value = Light.Resources["Brush." + name].Attribute("Color")?.Value.Trim() ?? string.Empty;
        const string Reference = "{StaticResource Color.";
        return value.StartsWith(Reference, StringComparison.Ordinal) ? Light.Color(value[Reference.Length..^1]) : value.ToLowerInvariant();
    }
}
