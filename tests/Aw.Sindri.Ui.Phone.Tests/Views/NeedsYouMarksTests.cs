using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A card that is picked shows the refusal it already had, so that mark speaks changes only. The note of a changed question comes on a new card.</summary>
[Trait("Lane", "integration")]
public sealed class NeedsYouMarksTests
{
    [Fact]
    public Task Only_the_refusal_of_a_card_speaks_changes_only() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NeedsYouMarksTests).Assembly).Dispatch(
        () =>
        {
            var card = Assert.IsType<IDataTemplate>(new NeedsYouView().Resources["Card"], exactMatch: false).Build(param: null);

            var marked = card!.GetLogicalDescendants().OfType<TextBlock>()
                .Where(static text => AutomationProperties.GetLiveSetting(text) != AutomationLiveSetting.Off).ToList();

            Assert.Equal([true, false], marked.Select(static text => text.Classes.Contains("on-change")));
        },
        TestContext.Current.CancellationToken);
}
