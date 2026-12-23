using Avalonia.Controls;
using Avalonia.Controls.Embedding;
using Avalonia.Headless;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Views;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Tests.Views;

/// <summary>A phone's top level is no <see cref="Window"/>: what the desktop gets from its window's style, the single view carries itself.</summary>
[Lane(TestLane.Integration)]
public sealed class SingleViewTopLevelTests
{
    [Fact]
    public Task Reduced_motion_reaches_the_stock_controls() => OnUi(static () => new ShellView(), static (view, _) =>
    {
        var toggle = new ToggleSwitch();
        view.SettingsSlot.Content = toggle;
        Dispatcher.UIThread.RunJobs();
        view.Classes.Set(SettingsTheme.ReducedMotionClass, value: false);
        Assert.NotEmpty(toggle.KnobTransitions ?? []);
        view.Classes.Set(SettingsTheme.ReducedMotionClass, value: true);
        Assert.Empty(toggle.KnobTransitions ?? []);
    });

    [Fact]
    public Task Text_with_no_class_has_the_body_size_and_follows_the_text_scale() => OnUi(static () => new ShellView(), Body);

    [Fact]
    public Task The_failed_start_has_the_body_size_too() => OnUi(static () => new StartFailedView("IOException"), Body);

    [Fact]
    public Task The_failed_start_takes_the_focus_so_a_screen_reader_speaks_its_title() => OnUi(static () => new StartFailedView("IOException"), static (_, root) =>
    {
        var focused = Assert.IsType<TextBlock>(root.FocusManager?.GetFocusedElement());
        Assert.Equal("Sindri couldn't start", focused.Text);
    });

    private static void Body(UserControl view, EmbeddableControlRoot root)
    {
        const double scaled = 19.5;
        Assert.True(root.TryFindResource("Type.Body.Size", out var size));
        Assert.Equal(Assert.IsType<double>(size), view.FontSize);
        Assert.True(root.TryFindResource("Font.Text", out var font));
        Assert.Equal(font, view.FontFamily);
        root.Resources["Type.Body.Size"] = scaled;
        Assert.Equal(scaled, view.FontSize);
    }

    private static Task OnUi<T>(Func<T> make, Action<T, EmbeddableControlRoot> body)
        where T : Control => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SingleViewTopLevelTests).Assembly).Dispatch(() =>
        {
            var view = make();
            // The headless platform makes no embedded root of its own, so this one sits on a window's surface. The window never shows.
            var surface = new Window { Width = 1280, Height = 800 }.PlatformImpl ?? throw new InvalidOperationException("a headless window has a surface");
            using var root = new EmbeddableControlRoot(surface) { Content = view };
            root.Prepare();
            root.StartRendering();
            Dispatcher.UIThread.RunJobs();
            Assert.IsNotType<Window>(TopLevel.GetTopLevel(view), exactMatch: false);
            body(view, root);
        }, TestContext.Current.CancellationToken);
}
