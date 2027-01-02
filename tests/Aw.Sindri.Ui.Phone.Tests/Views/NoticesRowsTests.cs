using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A change on the Notifications page keeps its controls, so the knob can slide and VoiceOver keeps its place.</summary>
[Trait("Lane", "integration")]
public sealed class NoticesRowsTests
{
    [Fact]
    public Task A_change_keeps_the_same_switch() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NoticesRowsTests).Assembly).Dispatch(
        () =>
        {
            var page = new NoticesViewModel(static () => Task.CompletedTask, static () => { }, static () => { });
            page.Show(refused: false, [Row("Off", on: false)]);
            var view = new PhoneView();
            view.Slot.Content = page;
            var window = new Window { Width = 381, Height = 678, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var knob = Knob(window);

            page.Show(refused: false, [Row("Turned on at the next connect", on: true)]);
            Dispatcher.UIThread.RunJobs();

            Assert.Same(knob, Knob(window));
            Assert.True(knob.IsChecked);
            window.Close();
        },
        TestContext.Current.CancellationToken);

    private static ToggleSwitch Knob(Window window) => Assert.Single(
        window.GetVisualDescendants().OfType<ToggleSwitch>(),
        static t => AutomationProperties.GetName(t)?.StartsWith("Notifications from", StringComparison.Ordinal) == true);

    private static NoticeRow Row(string line, bool on) =>
        new(ComputerId.Create("studio").Value, "studio-mac", line, on, new PhoneCommand(static () => { }));
}
