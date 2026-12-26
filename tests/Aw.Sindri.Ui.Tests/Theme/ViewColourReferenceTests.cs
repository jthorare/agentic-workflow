using System.Text.RegularExpressions;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Theme;

/// <summary>#6112: a colour, brush or shadow outside Theme/ is bound with DynamicResource, so it follows a theme change.</summary>
[Lane(TestLane.Unit)]
public sealed partial class ViewColourReferenceTests
{
    [GeneratedRegex(@"StaticResource\b[^}>]*\b(Brush|Color|Shadow)\.", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex StaticColour { get; }

    [Fact]
    public void No_view_binds_a_colour_once()
    {
        var theme = Path.DirectorySeparatorChar + "Theme" + Path.DirectorySeparatorChar;

        var found = UiSource.Axaml.Where(file => !file.Contains(theme, StringComparison.Ordinal))
            .SelectMany(static file => File.ReadLines(file).Where(line => StaticColour.IsMatch(line)).Select(line => Path.GetFileName(file) + ": " + line.Trim()));

        Assert.Empty(found);
    }
}
