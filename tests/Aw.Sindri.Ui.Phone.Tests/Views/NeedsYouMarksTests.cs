using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A card that is picked shows the refusal it already had: its marks speak changes only.</summary>
[Trait("Lane", "integration")]
public sealed class NeedsYouMarksTests
{
    [Fact]
    public Task The_refusals_of_a_card_speak_changes_only() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NeedsYouMarksTests).Assembly).Dispatch(
        () =>
        {
            var card = Assert.IsAssignableFrom<IDataTemplate>(new NeedsYouView().Resources["Card"]).Build(null);

            var marked = card!.GetLogicalDescendants().OfType<TextBlock>()
                .Where(static text => AutomationProperties.GetLiveSetting(text) != AutomationLiveSetting.Off).ToList();

            Assert.Equal(2, marked.Count);
            Assert.All(marked, static text => Assert.Contains("on-change", text.Classes));
        },
        TestContext.Current.CancellationToken);
}
