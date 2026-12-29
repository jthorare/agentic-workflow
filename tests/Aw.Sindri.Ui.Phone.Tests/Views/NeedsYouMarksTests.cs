using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A card that is picked shows the refusal and the sending line it already had, so those marks speak changes only. The note of a changed question comes on a new card.</summary>
[Trait("Lane", "integration")]
public sealed class NeedsYouMarksTests
{
    [Fact]
    public Task The_lines_that_answer_a_tap_speak_changes_only() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NeedsYouMarksTests).Assembly).Dispatch(
        () =>
        {
            var card = Assert.IsAssignableFrom<IDataTemplate>(new NeedsYouView().Resources["Card"]).Build(null);

            var marked = card!.GetLogicalDescendants().OfType<TextBlock>()
                .Where(static text => AutomationProperties.GetLiveSetting(text) != AutomationLiveSetting.Off).ToList();

            Assert.Equal([true, false, true], marked.Select(static text => text.Classes.Contains("on-change")));
        },
        TestContext.Current.CancellationToken);
}
