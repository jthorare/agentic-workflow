using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Theme;

/// <summary>#6112: the phone app follows the iPhone's light or dark setting, and the tokens it draws with can be read in both.</summary>
[Lane(TestLane.Unit)]
public sealed partial class PhoneThemeTests
{
    private const double TextAa = 4.5;
    private const double NonText = 3.0;

    // Words: each token the phone writes with, over each surface it writes on.
    private static readonly (string Foreground, string[] Backgrounds)[] _words =
    [
        ("Ink", ["Canvas", "Surface1", "Surface2", "PrimarySoft", "AttentionSoft", "ErrorSoft"]),
        ("InkMuted", ["Canvas", "Surface1", "Surface2", "PrimarySoft"]),
        ("InkSubtle", ["Canvas", "Surface1", "Surface2", "PrimarySoft"]),
        ("Link", ["Canvas", "Surface1", "Surface2"]),
        ("PrimaryHover", ["PrimarySoft"]),
        ("Error", ["Canvas", "Surface1", "Surface2", "ErrorSoft"]),
        ("ErrorChipText", ["ErrorSoft", "PrimarySoft"]),   // PrimarySoft: a computer's trouble on its selected row
        ("Success", ["Canvas", "Surface1", "SuccessSoft"]),
        ("Attention", ["Canvas", "Surface1", "AttentionSoft"]),
        ("OnPrimary", ["Primary"]),
        ("Canvas", ["Attention"]),   // the count on a tab's badge
        ("Terminal.Ink", ["Terminal.Canvas"]),
    ];

    // Marks: dots, strokes and borders that say something on their own.
    private static readonly (string Foreground, string[] Backgrounds)[] _marks =
    [
        ("Primary", ["Canvas", "Surface1", "PrimarySoft"]),   // PrimarySoft: the lit pill on the Live Wall
        ("Link", ["Canvas", "Surface1"]),
        ("Success", ["Canvas", "Surface1", "SuccessSoft"]),
        ("Attention", ["Canvas", "Surface1", "Surface2", "AttentionSoft"]),
        ("Error", ["Canvas", "Surface1", "ErrorSoft"]),
        ("InkSubtle", ["Canvas", "Surface1"]),
        ("InkMuted", ["Canvas", "Surface1"]),   // Canvas: a pane's dot
        ("Canvas", ["Success"]),   // the tick in a done step
    ];

    // No minimum, as on the desktop: lines that only separate.
    private static readonly string[] _exempt = ["Hairline", "HairlineStrong"];

    [GeneratedRegex(@"\b(Brush|Color)\.(?<name>[A-Z]\w*(\.[A-Z]\w*)*)\b", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Token { get; }

    private static string Phone => Path.Combine(UiSource.Root, "src", "Sindri", "Aw.Sindri.Ui.Phone");

    public static TheoryData<string, string, string, double> Pairs()
    {
        var data = new TheoryData<string, string, string, double>();
        foreach (var file in (string[])["Tokens.axaml", "Tokens.Light.axaml"])
        {
            foreach (var (pairs, minimum) in new[] { (_words, TextAa), (_marks, NonText) })
            {
                foreach (var (foreground, backgrounds) in pairs)
                {
                    foreach (var background in backgrounds)
                    {
                        data.Add(file, foreground, background, minimum);
                    }
                }
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Each_phone_pair_can_be_read_in_both_looks(string file, string foreground, string background, double minimum)
    {
        var ratio = TokenFile.Load(file).Contrast(foreground, background);

        Assert.True(ratio >= minimum, string.Create(CultureInfo.InvariantCulture, $"{file}: {foreground} on {background} is {ratio:F2}:1, below {minimum}"));
    }

    // The pairs above hold only while the views write with these inks.
    [Theory]
    [InlineData("Theme/PhoneStyles.axaml", "Border.chip.primary > TextBlock", "PrimaryHover")]
    [InlineData("Theme/PhoneStyles.axaml", "Border.glyph.primary > TextBlock", "PrimaryHover")]
    [InlineData("Theme/PhoneButtons.axaml", "Button.phone.looking:disabled", "InkSubtle")]
    [InlineData("Views/PickList.axaml", "Button.phone.row.on TextBlock.phone-problem", "ErrorChipText")]
    public void Words_on_a_tinted_surface_take_the_ink_that_can_be_read(string file, string selector, string token)
    {
        var foreground = XDocument.Load(Path.Combine(Phone, file)).Descendants()
            .Where(e => string.Equals(e.Attribute("Selector")?.Value, selector, StringComparison.Ordinal))
            .SelectMany(static style => style.Elements())
            .Single(static e => string.Equals(e.Attribute("Property")?.Value, "Foreground", StringComparison.Ordinal))
            .Attribute("Value")!.Value; // why: a setter names its value

        Assert.Equal("{DynamicResource Brush." + token + "}", foreground);
    }

    [Fact]
    public void Every_token_the_phone_draws_with_is_in_a_pair_or_exempt()
    {
        var known = _words.Concat(_marks).SelectMany(static p => p.Backgrounds.Append(p.Foreground)).Concat(_exempt).ToHashSet(StringComparer.Ordinal);
        var used = UiSource.Axaml.Concat(UiSource.Code)
            .Where(static f => f.StartsWith(Phone + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .SelectMany(static f => Token.Matches(File.ReadAllText(f)).Select(static m => m.Groups["name"].Value))
            .ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(used);
        Assert.Empty(used.Where(name => !known.Contains(name)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_phone_app_follows_the_phone_and_brings_the_light_tokens()
    {
        var app = XDocument.Load(Path.Combine(Phone, "Views", "PhoneApp.axaml"));

        Assert.Equal("Default", app.Root?.Attribute("RequestedThemeVariant")?.Value);
        var light = app.Descendants().SingleOrDefault(static e => e.Attribute("Source")?.Value.EndsWith("/Theme/Tokens.Light.axaml", StringComparison.Ordinal) ?? false);
        Assert.NotNull(light);
        Assert.Contains(light.Ancestors(), static a => string.Equals(a.Name.LocalName, "ResourceDictionary.ThemeDictionaries", StringComparison.Ordinal));
    }

    [Fact]
    public void The_iPhone_head_does_not_hold_the_app_to_one_look()
    {
        var plist = File.ReadAllText(Path.Combine(UiSource.Root, "src", "Sindri", "Aw.Sindri.Ui.iOS.Host", "Info.plist"));

        Assert.DoesNotContain("UIUserInterfaceStyle", plist, StringComparison.Ordinal);
    }
}
