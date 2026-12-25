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

    private static TokenFile Light => _light.Value;

    public static TheoryData<string, string, double> LightPairs => new()
    {
        { "Ink", "Canvas", TextAa },
        { "Ink", "Surface1", TextAa },
        { "Ink", "Surface2", TextAa },
        { "InkMuted", "Canvas", TextAa },
        { "InkMuted", "Surface1", TextAa },
        { "InkMuted", "Surface2", TextAa },
        { "InkMuted", "Surface3", TextAa },
        { "InkMuted", "PrimarySoft", TextAa },
        { "InkSubtle", "Canvas", TextAa },
        { "InkSubtle", "Surface1", TextAa },
        { "InkSubtle", "Surface2", TextAa },
        { "InkSubtle", "Surface3", TextAa },
        { "InkSubtle", "PrimarySoft", TextAa },
        { "InkSubtle", "ErrorSoft", TextAa },
        { "PrimaryHover", "Canvas", TextAa },
        { "PrimaryHover", "PrimarySoft", TextAa },
        { "PrimaryHover", "Surface1", NonText },
        { "PrimaryHover", "Surface2", NonText },
        { "PrimaryHover", "Surface3", NonText },
        { "Primary", "Canvas", NonText },
        { "Primary", "Surface1", NonText },
        { "OnPrimary", "Primary", TextAa },
        { "OnPrimary", "PrimaryHoverFill", TextAa },
        { "OnPrimary", "PrimaryPressed", TextAa },
        { "OnPrimary", "ErrorFill", TextAa },
        { "OnPrimary", "ErrorFillHover", TextAa },
        { "OnPrimary", "ErrorFillPressed", TextAa },
        { "Link", "Surface1", TextAa },
        { "Link", "Surface2", TextAa },
        { "Link", "Surface3", TextAa },
        { "Error", "Canvas", TextAa },
        { "Error", "Surface1", TextAa },
        { "Error", "Surface2", TextAa },
        { "Error", "ErrorSoft", TextAa },
        { "Ink", "ErrorSoft", TextAa },
        { "Success", "Canvas", TextAa },
        { "Success", "Surface1", TextAa },
        { "Success", "Surface2", TextAa },
        { "Success", "SuccessSoft", TextAa },
        { "Attention", "Canvas", TextAa },
        { "Attention", "Surface1", TextAa },
        { "Attention", "Surface2", TextAa },
        { "Attention", "AttentionSoft", TextAa },
        { "Ink", "AttentionSoft.Hover", TextAa },
        { "Ink", "AttentionSoft.Pressed", TextAa },
        { "Ink", "AttentionFill", TextAa },
        { "Wire", "Canvas", NonText },
        { "Wire", "Surface1", NonText },
        { "Wire", "Surface2", NonText },
        { "WireHi", "Canvas", NonText },
        { "WireHi", "Surface1", NonText },
        { "RingAnchor", "Canvas", NonText },
        { "RingAnchor", "Surface1", NonText },
        { "Violet", "VioletSoft", TextAa },
        { "Violet", "Surface1", TextAa },
        { "Violet", "Surface2", TextAa },
        { "Outline", "Canvas", NonText },
        { "Outline", "Surface1", NonText },
        { "Outline", "Surface2", NonText },
        { "Outline", "Surface3", NonText },
        { "Outline", "Surface4", NonText },
    };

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
