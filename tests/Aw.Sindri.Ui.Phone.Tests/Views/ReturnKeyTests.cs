using System.Xml.Linq;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Every phone box that accepts Return says that the keyboard's Return key is a Return key (issue 6137).</summary>
[Trait("Lane", "integration")]
public sealed class ReturnKeyTests
{
    // why: without it iOS shows Done and closes the keyboard after it, while the box keeps its focus, so a tap opens nothing
    [Fact]
    public void A_box_that_accepts_Return_keeps_the_keyboard()
    {
        var views = Directory.GetFiles(Path.Combine(Root(), "src", "Sindri", "Aw.Sindri.Ui.Phone"), "*.axaml", SearchOption.AllDirectories);
        var boxes = views
            .SelectMany(static file => XDocument.Load(file).Descendants().Select(box => (File: Path.GetFileName(file), Box: box)))
            .Where(static found => string.Equals((string?)found.Box.Attribute("AcceptsReturn"), "True", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.Contains(boxes, static found => string.Equals(found.File, "MateChatView.axaml", StringComparison.Ordinal));
        var wrong = boxes.Where(static found => !string.Equals((string?)found.Box.Attribute("TextInputOptions.ReturnKeyType"), "Return", StringComparison.Ordinal)).Select(static found => found.File);
        Assert.False(wrong.Any(), $"Add TextInputOptions.ReturnKeyType=\"Return\" to the box with AcceptsReturn in: {string.Join(", ", wrong)}");
    }

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "AgenticWorkflow.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("No AgenticWorkflow.slnx above the tests.");
    }
}
