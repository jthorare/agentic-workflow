using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A failed read of Needs You keeps its words whole beside, or over, "Try again".</summary>
[Trait("Lane", "integration")]
public sealed class NeedsYouUnreadRoomTests
{
    private const double Largest = 53d / 17;

    [Theory]
    [InlineData(381, 678)]
    [InlineData(866, 669)]
    public Task The_error_keeps_its_words_whole_at_the_largest_text(int width, int height) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NeedsYouUnreadRoomTests).Assembly).Dispatch(
        () =>
        {
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, Largest);
            try
            {
                var view = new PhoneView();
                view.Slot.Content = PhoneFixtures.Make("7f-needs-you-unread");
                var window = new Window { Width = width, Height = height, Content = view };
                window.Show();
                Dispatcher.UIThread.RunJobs();

                var alarm = Assert.Single(window.GetVisualDescendants().OfType<Border>(), static b => b.IsEffectivelyVisible && b.Classes.Contains("alarm"));
                var button = Assert.Single(alarm.GetVisualDescendants().OfType<Button>());
                var words = Assert.Single(alarm.GetVisualDescendants().OfType<TextBlock>(), static t => t.Classes.Contains("once"));
                Lines.NoWordIsCut(words);
                Assert.True(words.Bounds.Width >= 7 * words.FontSize, "the error has too little width");
                Assert.True(button.Bounds.Height >= 44, "Try again is too low");
                window.Close();
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }
        },
        TestContext.Current.CancellationToken);
}
