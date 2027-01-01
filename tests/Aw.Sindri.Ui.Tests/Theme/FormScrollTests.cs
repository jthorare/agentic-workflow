using System.Globalization;
using System.Xml.Linq;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Theme;

/// <summary>Issue 7232: a scrollbar is drawn over what scrolls, so a column of fields keeps free room for it on its right.</summary>
[Lane(TestLane.Unit)]
public sealed class FormScrollTests
{
    private const double BarRoom = 12;

    [Fact]
    public void Every_scrolling_column_of_fields_keeps_room_for_its_scrollbar()
    {
        var columns = UiSource.Axaml
            .SelectMany(file => XDocument.Load(file).Descendants()
                .Where(static element => Is(element, "ScrollViewer") && !string.Equals(Says(element, "VerticalScrollBarVisibility"), "Disabled", StringComparison.Ordinal) && HasFields(element))
                .Select(element => (File: Path.GetFileName(file), Column: element)))
            .ToArray();

        Assert.NotEmpty(columns);
        Assert.Empty(columns.Where(static c => !HasRoom(c.Column)).Select(static c => $"{c.File}: give the ScrollViewer Classes=\"form-scroll\""));
    }

    // a field of a row (inside a template) lies inside that row's own padding
    private static bool HasFields(XElement element) => element.Elements()
        .Where(static child => !child.Name.LocalName.EndsWith("Template", StringComparison.Ordinal))
        .Any(static child => Is(child, "TextBox") || Is(child, "ComboBox") || Is(child, "ToggleSwitch") || child.Name.LocalName.EndsWith("Form", StringComparison.Ordinal) || HasFields(child));

    private static bool HasRoom(XElement column) =>
        Says(column, "Classes")?.Split(' ').Contains("form-scroll", StringComparer.Ordinal) == true
        || column.Elements().Any(static content => Right(Says(content, "Margin")) >= BarRoom);

    // Avalonia's forms of a thickness: all; left and right, top and bottom; left, top, right, bottom
    private static double Right(string? margin) => margin?.Split(',') switch
    {
        [var all] => Number(all),
        [var across, _] => Number(across),
        [_, _, var right, _] => Number(right),
        _ => 0,
    };

    private static double Number(string text) => double.TryParse(text, CultureInfo.InvariantCulture, out var number) ? number : 0;

    private static bool Is(XElement element, string name) => string.Equals(element.Name.LocalName, name, StringComparison.Ordinal);

    private static string? Says(XElement element, string attribute) => element.Attribute(attribute)?.Value;
}
