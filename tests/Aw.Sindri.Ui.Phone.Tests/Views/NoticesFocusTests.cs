using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A Focus mode can keep a notification silent, so the page says it.</summary>
[Trait("Lane", "unit")]
public sealed class NoticesFocusTests
{
    private const string Says = "A Focus mode can keep the phone silent, unless you allow Sindri in it. Needs You still lists what waits.";

    [Fact]
    public Task The_page_says_that_a_Focus_mode_keeps_the_phone_silent() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NoticesFocusTests).Assembly).Dispatch(
        () =>
        {
            var view = new PhoneView();
            view.Slot.Content = PhoneFixtures.Make("L4-notifications");
            var window = new Window { Width = 381, Height = 678, Content = view };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();

                Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && string.Equals(t.Text, Says, StringComparison.Ordinal));
            }
            finally
            {
                window.Close();
            }
        },
        TestContext.Current.CancellationToken);
}
