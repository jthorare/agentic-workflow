using System.Reflection;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Embedding;
using Aw.UiDriver.Core;
using Aw.UiDriver.Core.Protocol;

namespace Aw.UiDriver.Avalonia.Tests;

/// <summary>An app with one view and no window, as a phone app has (issue 5672): the driver sees and works its screen as it does a desktop window.</summary>
public sealed class SingleViewTests
{
    private static readonly Selector _save = new(AutomationId: "save");

    [Fact, Trait("Lane", "integration")]
    public async Task The_screen_of_an_app_with_one_view_is_read_pressed_and_drawn()
    {
        var (host, saved) = await Open();

        var found = await host.Search(new SearchRequest(_save));
        var pressed = await host.Click(new ClickRequest(_save));
        var picture = await host.Screenshot(new ScreenshotRequest());

        Assert.Equal("Save", Assert.Single(found.Value.Matches).Text);
        Assert.True(pressed.IsSuccess);
        Assert.Equal(1, saved.Runs);
        Assert.NotEmpty(picture.Value);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_size_of_a_screen_that_is_no_window_is_told_and_never_changed()
    {
        var (host, _) = await Open();

        var now = await host.WindowSize(new WindowRequest());
        var asked = await host.WindowSize(new WindowRequest(200, 100));

        Assert.True(now.Value.Width > 0);
        Assert.Equal(UiDriverErrors.Invalid.Code, asked.Error.Code);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_view_that_is_not_on_the_screen_yet_gives_no_root()
    {
        var root = await TestScreen.OnUi(static () => UiDriverAppBuilderExtensions.RootOf(OneView.With(new Button())));

        Assert.Null(root);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_desktop_app_still_gives_its_main_window()
    {
        var (root, main) = await TestScreen.OnUi(static () =>
        {
            using var desktop = new ClassicDesktopStyleApplicationLifetime { MainWindow = new Window() };
            return (UiDriverAppBuilderExtensions.RootOf(desktop), desktop.MainWindow);
        });

        Assert.NotNull(main);
        Assert.Same(main, root);
    }

    private static async Task<(DriverHost Host, CountingCommand Saved)> Open()
    {
        var saved = new CountingCommand();
        var lifetime = await TestScreen.OnUi(() =>
        {
            var save = new Button { Content = "Save", Command = saved, Width = 80, Height = 30 };
            AutomationProperties.SetAutomationId(save, "save");
            var view = new StackPanel { Children = { save } };
            var screen = PhoneScreen();
            screen.Content = view;
            screen.Prepare();
            screen.StartRendering();
            return OneView.With(view);
        });
        return (new DriverHost(() => UiDriverAppBuilderExtensions.RootOf(lifetime), TimeProvider.System), saved);
    }

    // The root a phone app has: a top level that is no window. The headless platform makes none, so this puts one on a window's platform half. Both are
    // public, but Avalonia's reference assemblies hide them, so they are reached by name; its version is pinned.
    private static EmbeddableControlRoot PhoneScreen()
    {
        var platform = typeof(TopLevel).GetProperty("PlatformImpl")?.GetValue(new Window { Width = 300, Height = 200 });
        return Assert.IsType<EmbeddableControlRoot>(Activator.CreateInstance(typeof(EmbeddableControlRoot), platform));
    }

    // Avalonia lets no code outside it implement a lifetime, so this one is made at run time.
#pragma warning disable CA1852 // DispatchProxy makes a type that inherits this one
    internal class OneView : DispatchProxy
#pragma warning restore CA1852
    {
        private Control? _view;

        internal static ISingleViewApplicationLifetime With(Control view)
        {
            var lifetime = Create<ISingleViewApplicationLifetime, OneView>();
            ((OneView)(object)lifetime)._view = view;
            return lifetime;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            string.Equals(targetMethod?.Name, "get_MainView", StringComparison.Ordinal) ? _view : throw new NotSupportedException(targetMethod?.Name);
    }
}
