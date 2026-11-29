using System.Globalization;
using System.Xml.Linq;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Theme;

/// <summary>
/// Text links show a visible hover (#4537). Brush.Link (#7480ee) to Brush.PrimaryHover (#828fff) is only 1.21:1, so the colour step alone is
/// faint: every text link also underlines under the pointer. Connect Linear and the queue's Create item link had no hover style of their own.
/// The focused region's heading (#4538) is text under the large-text size, so it draws in Brush.Link (4.5:1 or more), not Brush.Primary (3.89:1).
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinkHoverTests
{
    private const double TextAa = 4.5;
    private static readonly XNamespace _x = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly TokenFile _tokens = TokenFile.Load();

    private static XDocument Load(string file) => XDocument.Load(Path.Combine(UiSource.Library, file));

    private static string? Setter(string file, string selector, string property) =>
        Load(file).Descendants()
            .Where(e => string.Equals(e.Name.LocalName, "Style", StringComparison.Ordinal) && string.Equals(e.Attribute("Selector")?.Value, selector, StringComparison.Ordinal))
            .SelectMany(style => style.Elements())
            .Where(e => string.Equals(e.Attribute("Property")?.Value, property, StringComparison.Ordinal))
            .Select(e => e.Attribute("Value")?.Value)
            .SingleOrDefault();

    // The style targets :is(TextBlock), not TextBlock: Fluent's Button presents string content as an AccessText (a TextBlock subclass, for its
    // access key), and a type selector matches only the exact type. The frames tests check the underline on the drawn text.
    [Theory]
    [InlineData("Views/Shell/ShellStyles.axaml", "Button.accent-link:pointerover :is(TextBlock)")]
    [InlineData("Views/Context/Whole/WholeMapView.axaml", "Button.panel-action:pointerover :is(TextBlock)")]
    [InlineData("Views/Todo/FromElsewhereLine.axaml", "Button.elsewhere-part.action-link:pointerover :is(TextBlock)")]
    public void A_text_link_underlines_under_the_pointer(string file, string selector) =>
        Assert.Equal("Underline", Setter(file, selector, "TextDecorations"));

    [Fact]
    public void Connect_Linear_brightens_under_the_pointer() =>
        Assert.Equal("{DynamicResource Brush.PrimaryHover}", Setter("Views/Todo/FromElsewhereLine.axaml", "Button.elsewhere-part.action-link:pointerover :is(TextBlock)", "Foreground"));

    // A plain Button with Classes="clickable" got Fluent's grey pointerover box: the class only styles a Border.
    [Fact]
    public void The_queue_Create_item_link_is_an_accent_link()
    {
        var link = Load("Views/Queue/QueuePage.axaml").Descendants().Single(e => string.Equals(e.Attribute(_x + "Name")?.Value, "QueueCreateLink", StringComparison.Ordinal));
        var classes = (link.Attribute("Classes")?.Value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);

        Assert.Contains("accent-link", classes, StringComparer.Ordinal);
        Assert.Null(link.Attribute("Foreground"));
    }

    [Fact]
    public void The_focused_region_heading_draws_in_Brush_Link_with_4_5_to_1_on_its_panel()
    {
        Assert.Equal("{DynamicResource Brush.Link}", Setter("Views/Shell/HomePage.axaml", "TextBlock.region-focus", "Foreground"));
        var ratio = _tokens.Contrast("Link", "Surface1");
        Assert.True(ratio >= TextAa, string.Create(CultureInfo.InvariantCulture, $"Brush.Link on Surface1 is {ratio:F2}:1, below {TextAa}"));
    }
}
