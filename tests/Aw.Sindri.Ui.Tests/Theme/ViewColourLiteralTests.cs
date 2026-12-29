using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia.Media;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Theme;

/// <summary>
/// #6112: a view takes its colours from the tokens, so the light look reaches it. The hex check is in ContrastTests; this
/// one covers named colours and box shadows in axaml, and colours built in code.
/// </summary>
[Lane(TestLane.Unit)]
public sealed partial class ViewColourLiteralTests
{
    private static readonly HashSet<string> _named = new(
        typeof(Colors).GetProperties(BindingFlags.Public | BindingFlags.Static).Select(static p => p.Name)
            .Where(static n => !string.Equals(n, nameof(Colors.Transparent), StringComparison.Ordinal)),
        StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> _colourProperties = new(
        ["Background", "Foreground", "Fill", "Stroke", "BorderBrush", "Color", "Brush", "CaretBrush", "SelectionBrush", "SelectionForegroundBrush"],
        StringComparer.Ordinal);

    // Every colour a .cs file of the app may build, by file. A new one fails here: bind a Brush.* token instead, and raise
    // the number only for a colour that must not follow the theme.
    private static readonly Dictionary<string, int> _codeColours = new(StringComparer.Ordinal)
    {
        ["GraphCanvas.Drawing.cs"] = 1,      // fallback for a missing resource, as are the ones marked so below
        ["GraphStage.cs"] = 3,               // fallback
        ["ContextMapWorld.cs"] = 1,          // fallback
        ["AreaBrush.cs"] = 1,                // fallback
        ["WholeMapCanvas.Draw.cs"] = 1,      // fallback
        ["WholeMapView.axaml.cs"] = 1,       // fallback
        ["MiniMapControl.cs"] = 1,           // fallback
        ["TickBar.cs"] = 1,                  // fallback
        ["ZoomBorder.Dots.cs"] = 1,          // fallback
        ["RowGlyphPainter.cs"] = 1,          // fallback
        ["PhoneApp.axaml.cs"] = 1,           // fallback
        ["GraphEdgesControl.cs"] = 2,        // fallback, and a text measured but never drawn
        ["RefFit.cs"] = 1,                   // a text measured, never drawn
        ["TerminalPaneControl.cs"] = 2,      // fallback, and the cell's size measured
        ["TerminalPalette.cs"] = 4,          // what an agent prints: the pane is dark in both looks
        ["TrayMarks.cs"] = 2,                // the system's tray, not the app's window
    };

    [GeneratedRegex(@"\b(Colors|Brushes)\.(?!Transparent\b)[A-Z]\w*|\bColor\.(Parse|TryParse|FromRgb|FromArgb|FromUInt32|FromHsv|FromHsl)\b|\bnew (Avalonia\.Media\.)?Color\(|\b(Brush|BoxShadows?)\.Parse\b|\bnew BoxShadows?\b", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CodeColour { get; }

    [Fact]
    public void No_axaml_names_a_colour_or_writes_a_shadow()
    {
        var found =
            from file in UiSource.Axaml
            where !IsPalette(Path.GetFileName(file))
            from element in XDocument.Load(file).Descendants()
            from attribute in element.Attributes()
            where IsLiteral(element, attribute)
            select $"{Path.GetFileName(file)}: <{element.Name.LocalName} {attribute.Name.LocalName}=\"{attribute.Value}\">";

        Assert.Empty(found);
    }

    [Fact]
    public void Code_builds_no_new_colour()
    {
        var found = UiSource.Code
            .Select(static file => (Name: Path.GetFileName(file), Count: File.ReadLines(file)
                .Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal))
                .Sum(static line => CodeColour.Count(line))))
            .Where(static f => f.Count > 0)
            .Select(static f => Line(f.Name, f.Count))
            .Order(StringComparer.Ordinal);

        Assert.Equal(_codeColours.Select(static f => Line(f.Key, f.Value)).Order(StringComparer.Ordinal), found, StringComparer.Ordinal);
    }

    // The setup meter on Home sits on a Surface1 card; its empty track shows on the card, and its fill at 3:1 on the track.
    [Theory]
    [InlineData("Tokens.axaml")]
    [InlineData("Tokens.Light.axaml")]
    public void The_home_setup_meter_shows_its_track_on_the_card_and_its_fill_on_the_track(string tokens)
    {
        var file = TokenFile.Load(tokens);
        var track = MeterBrush("Background");
        var fill = MeterBrush("Foreground");

        Assert.True(file.Contrast(track, "Surface1") >= 1.2, $"{tokens}: the track {track} is the card's own colour");
        Assert.True(file.Contrast(fill, track) >= 3.0, $"{tokens}: the fill {fill} is under 3:1 on the track {track}");
    }

    // The token behind a setter of Home's meter style.
    private static string MeterBrush(string property)
    {
        var value = XDocument.Load(Path.Combine(UiSource.Library, "Views", "Shell", "HomePage.axaml")).Descendants()
            .Where(static e => string.Equals(e.Attribute("Selector")?.Value, "ProgressBar.home-meter", StringComparison.Ordinal))
            .SelectMany(static style => style.Elements())
            .Single(e => string.Equals(e.Attribute("Property")?.Value, property, StringComparison.Ordinal))
            .Attribute("Value")!.Value; // why: the setter is the line above

        return value["{DynamicResource Brush.".Length..^1];
    }

    private static string Line(string file, int count) => string.Create(CultureInfo.InvariantCulture, $"{file}: {count}");

    private static bool IsPalette(string file) =>
        file.StartsWith("Tokens", StringComparison.Ordinal) || file.StartsWith("FluentOverrides", StringComparison.Ordinal);

    private static bool IsLiteral(XElement element, XAttribute attribute)
    {
        // A setter names its property in one attribute and the colour in another.
        var property = string.Equals(attribute.Name.LocalName, "Value", StringComparison.Ordinal)
            ? element.Attribute("Property")?.Value ?? string.Empty
            : attribute.Name.LocalName;
        property = property[(property.LastIndexOf('.') + 1)..];
        var value = attribute.Value.Trim();

        return string.Equals(property, "BoxShadow", StringComparison.Ordinal)
            ? !value.StartsWith('{') && !string.Equals(value, "none", StringComparison.OrdinalIgnoreCase)
            : _colourProperties.Contains(property) && _named.Contains(value);
    }
}
