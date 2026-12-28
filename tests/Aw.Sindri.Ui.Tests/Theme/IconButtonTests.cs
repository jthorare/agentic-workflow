using System.Xml.Linq;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Theme;

/// <summary>An icon button is a bare mark (Views/Controls/ButtonStyles.axaml), so every one in the app says what it does.</summary>
[Lane(TestLane.Unit)]
public sealed class IconButtonTests
{
    [Fact]
    public void Every_icon_button_has_a_name_and_a_tooltip()
    {
        var icons = UiSource.Axaml
            .SelectMany(file => XDocument.Load(file).Descendants()
                .Where(element => element.Name.LocalName.EndsWith("Button", StringComparison.Ordinal) && Says(element, "Classes")?.Split(' ').Contains("icon", StringComparer.Ordinal) == true)
                .Select(element => (File: Path.GetFileName(file), Button: element)))
            .ToArray();

        Assert.NotEmpty(icons);
        Assert.Empty(icons.Where(icon => Says(icon.Button, "ToolTip.Tip") is null || Says(icon.Button, "AutomationProperties.Name") is null)
            .Select(icon => $"{icon.File}: {icon.Button.Attributes().FirstOrDefault(a => a.Name.LocalName == "Name")?.Value ?? icon.Button.Name.LocalName}"));
    }

    private static string? Says(XElement element, string attribute) => element.Attribute(attribute)?.Value;
}
