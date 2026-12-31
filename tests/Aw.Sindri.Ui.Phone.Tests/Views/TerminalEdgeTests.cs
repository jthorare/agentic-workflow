using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A terminal page keeps off the screen's left edge, as the other pages do, on the closed phone.</summary>
[Trait("Lane", "integration")]
public sealed class TerminalEdgeTests
{
    private const double Edge = 8;

    [Theory]
    [InlineData("8d-card-terminal")]
    [InlineData("12b-session-terminal")]
    public Task Back_keeps_off_the_edge(string fixture) => OnUi(async () =>
    {
        var window = Open(fixture);
        var back = await Shown<Button>(window, static b => string.Equals(AutomationProperties.GetName(b), "Back", StringComparison.Ordinal));

        Assert.True(back.TranslatePoint(default, window)!.Value.X >= Edge - 0.5, $"Back stands at {back.TranslatePoint(default, window)}");
        window.Close();
    });

    [Fact]
    public Task The_Mate_s_terminal_keeps_off_the_edge() => OnUi(async () =>
    {
        var window = Open("9c-mate-terminal");
        var pane = await Shown<TerminalPaneControl>(window, static _ => true);
        var screen = pane.FindAncestorOfType<ScrollViewer>()!;

        Assert.True(screen.TranslatePoint(default, window)!.Value.X >= Edge - 0.5, $"the terminal starts at {screen.TranslatePoint(default, window)}");
        window.Close();
    });

    private static Window Open(string fixture)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static async Task<T> Shown<T>(Window window, Func<T, bool> which)
        where T : Control
    {
        for (var i = 0; ; i++)
        {
            Dispatcher.UIThread.RunJobs();
            if (window.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.IsEffectivelyVisible && which(c)) is { } found)
            {
                return found;
            }

            Assert.True(i < 500, $"no {typeof(T).Name} came to the screen");
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }
    }

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TerminalEdgeTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
