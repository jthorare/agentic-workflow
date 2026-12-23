using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views;
using Aw.Sindri.Ui.Views.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Views;

/// <summary>
/// The shell is a view, not a window: a head with one view (a phone) gets <see cref="ShellView"/> from the app, the view
/// takes the shell's keys in any window, and the desktop's shell window shows that same view.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class ShellViewTests : IDisposable
{
    private static readonly RawInputModifiers _command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    private readonly FakeTimeProvider _clock = new(A.Noon);
    private readonly FakeTray _tray = new();
    private SindriApp? _app;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _app?.Dispose();

    private static async Task OnUi(Func<Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ShellViewTests).Assembly)
            .Dispatch(async () =>
            {
                await body();
                return true;
            }, Token);

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10, Token);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private async Task<ShellViewModel> Shell()
    {
        var records = new InMemoryEndpointRecords();
        records.Write(A.Record());
        var shell = new ShellViewModel(records, new FakeSindriApi(), _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        return shell;
    }

    private static void Press(Window window, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None, string? symbol = null)
    {
        window.KeyPress(key, modifiers, physical, symbol);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task A_single_view_lifetime_shows_the_shell_view_with_settings_and_no_tray() => OnUi(async () =>
    {
        var (lifetime, single) = SingleView.Make();
        await using var instance = new FakeSingleInstance(new FakeInstanceChannel());
        var app = SindriApp.Create(new(new InMemoryEndpointRecords(), new InMemoryHumanToken(), new InMemoryPreferencesStore(), new FakeMotionPreference(), instance, _tray), _clock);
        _app = app;
        app.End = static (_, _) => { };
        app.ApplicationLifetime = lifetime;
        app.Initialize();
        app.OnFrameworkInitializationCompleted();
        await Until(() => single.MainView is not null);

        var view = Assert.IsType<ShellView>(single.MainView);
        _ = Assert.IsType<ShellViewModel>(view.DataContext);
        _ = Assert.IsType<SettingsView>(view.SettingsSlot.Content);
        Assert.Null(_tray.Shown);   // a phone has no tray
    });

    [Fact]
    public Task The_shell_view_takes_the_shell_keys_in_a_plain_window_with_focus_on_nothing() => OnUi(async () =>
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var shell = await Shell();
        var window = new Window { Width = 1280, Height = 800, Content = new ShellView { DataContext = shell } };
        try
        {
            window.Show();
            _ = shell.Run(stop.Token);
            await Until(() => shell.State == ShellState.Normal);
            window.UpdateLayout();

            Press(window, Key.OemComma, PhysicalKey.Comma, _command, ",");
            Assert.Equal(PageId.Settings, shell.CurrentPage);

            Press(window, Key.OemQuestion, PhysicalKey.Slash, RawInputModifiers.Shift, "?");
            Assert.True(shell.Shortcuts.IsOpen, "? opens the shortcuts sheet");
            Press(window, Key.Escape, PhysicalKey.Escape);
            Assert.False(shell.Shortcuts.IsOpen, "Esc closes it");
            Assert.NotNull(window.FocusManager?.GetFocusedElement());   // focus is never lost (UI spec §11.2)
        }
        finally
        {
            await stop.CancelAsync();
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    });

    [Fact]
    public Task The_shell_window_shows_the_shell_view_and_still_finds_its_parts_by_name() => OnUi(async () =>
    {
        var shell = await Shell();
        var window = new ShellWindow { DataContext = shell };
        try
        {
            window.Show();
            window.UpdateLayout();

            var view = Assert.Single(window.GetVisualDescendants().OfType<ShellView>());
            Assert.Same(shell, view.DataContext);
            Assert.True(view.IsVisualAncestorOf(window.Get<Border>("Page")), "the page is inside the view");
            Assert.Same(window.SettingsSlot, view.SettingsSlot);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    });

    // Staying open after a failed start needs words on the screen (a phone app can't end itself): the code, never the exception's text.
    [Fact]
    public Task A_failed_start_under_a_single_view_lifetime_shows_the_error_with_its_code() => OnUi(async () =>
    {
        var (lifetime, single) = SingleView.Make();
        await using var instance = new FakeSingleInstance(new FakeInstanceChannel());
        var app = SindriApp.Create(new(new InMemoryEndpointRecords(), new InMemoryHumanToken(), new BrokenPreferences(), new FakeMotionPreference(), instance, _tray), _clock);
        _app = app;
        var ended = false;
        app.End = (_, _) => ended = true;
        app.ApplicationLifetime = lifetime;
        app.Initialize();
        app.OnFrameworkInitializationCompleted();
        await Until(() => single.MainView is not null);

        var view = Assert.IsType<Control>(single.MainView, exactMatch: false);
        Assert.IsNotType<ShellView>(view);
        var words = string.Join(' ', view.GetLogicalDescendants().OfType<TextBlock>().Select(static t => t.Text));
        Assert.Contains("SND-UI-004", words, StringComparison.Ordinal);
        Assert.DoesNotContain("/secret/path", words, StringComparison.Ordinal);
        Assert.False(ended, "a single-view app is not ended");
    });

    // Copy and open-link act on the top level the view is in: under a single-view lifetime there is no main window to ask.
    [Fact]
    public Task Copy_reaches_the_clipboard_of_the_top_level_that_shows_the_single_view() => OnUi(async () =>
    {
        var (lifetime, single) = SingleView.Make();
        await using var instance = new FakeSingleInstance(new FakeInstanceChannel());
        var app = SindriApp.Create(new(new InMemoryEndpointRecords(), new InMemoryHumanToken(), new InMemoryPreferencesStore(), new FakeMotionPreference(), instance, _tray), _clock);
        _app = app;
        app.End = static (_, _) => { };
        app.ApplicationLifetime = lifetime;
        app.Initialize();
        app.OnFrameworkInitializationCompleted();
        await Until(() => single.MainView is not null);
        var host = new Window { Content = single.MainView };   // the phone's own top level, played by a plain window
        try
        {
            host.Show();

            Assert.Same(host, app.TopLevel());
            Assert.True(await new AvaloniaClipboard(app.TopLevel).SetText("sindri status", Token));
            Assert.Equal("sindri status", await host.Clipboard!.TryGetTextAsync());
            _ = await new AvaloniaLauncher(app.TopLevel).OpenUri(new Uri("https://example.invalid/"), Token);   // asks the same top level; the headless platform's answer is its own
        }
        finally
        {
            host.Close();
            Dispatcher.UIThread.RunJobs();
        }
    });

    // A phone takes the view out of its top level and puts it back (a scene that goes and returns): one key is still one step, and a view that is out takes none.
    [Fact]
    public Task The_shell_view_attached_detached_and_attached_again_takes_each_key_once() => OnUi(async () =>
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var shell = await Shell();
        var view = new ShellView { DataContext = shell };
        var window = new Window { Width = 1280, Height = 800, Content = view };
        try
        {
            window.Show();
            _ = shell.Run(stop.Token);
            await Until(() => shell.State == ShellState.Normal);
            window.Content = null;
            Dispatcher.UIThread.RunJobs();

            Press(window, Key.OemComma, PhysicalKey.Comma, _command, ",");
            Assert.NotEqual(PageId.Settings, shell.CurrentPage);   // out of the window: the window's keys are not the shell's

            window.Content = view;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.True(view.Get<Border>("Page").Focus(NavigationMethod.Tab));
            Press(window, Key.F6, PhysicalKey.F6);

            // One step from the page is the top bar; a key taken twice would come back round to the page.
            Assert.True(window.FocusManager?.GetFocusedElement() is Visual focused && view.Get<Control>("TopBar").IsVisualAncestorOf(focused), "F6 moved one region");
        }
        finally
        {
            await stop.CancelAsync();
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    });

    // Avalonia's own Tab step runs on the top level. The shell's keys come first, as they did when the shell was the window: else the Tab rules never run.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Tab_reaches_the_shell_before_Avalonia_moves_focus(bool focusOnThePage) => OnUi(async () =>
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var shell = await Shell();
        var view = new ShellView { DataContext = shell };
        var window = new Window { Width = 1280, Height = 800, Content = view };
        try
        {
            window.Show();
            _ = shell.Run(stop.Token);
            await Until(() => shell.State == ShellState.Normal);
            window.UpdateLayout();
            InputElement aimed = focusOnThePage ? view.Get<Border>("Page") : window;
            _ = aimed.Focus(NavigationMethod.Tab);   // false when it has focus already
            Assert.Same(aimed, window.FocusManager?.GetFocusedElement() ?? window);   // nothing focused: the key goes to the window
            Press(window, Key.G, PhysicalKey.G, symbol: "g");
            Assert.True(shell.IsChordPending);

            Press(window, Key.Tab, PhysicalKey.Tab);

            Assert.False(shell.IsChordPending, "Tab ends the chord");
        }
        finally
        {
            await stop.CancelAsync();
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    });

    private sealed class BrokenPreferences : IPreferencesStore
    {
        public string Location => "/secret/path/preferences.json";

        public ValueTask<byte[]?> Read(CancellationToken cancellationToken) => throw new InvalidOperationException("can't read /secret/path");

        public ValueTask Write(byte[] contents, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }

    // Avalonia does not let user code implement its lifetime interfaces at compile time, and its own single-view lifetimes
    // live in the phone and browser heads: a runtime proxy stands in for one.
#pragma warning disable CA1852 // why: DispatchProxy derives from this class at run time
    private class SingleView : System.Reflection.DispatchProxy
#pragma warning restore CA1852
    {
        public Control? MainView { get; private set; }

        public static (ISingleViewApplicationLifetime Lifetime, SingleView State) Make()
        {
            var lifetime = Create<ISingleViewApplicationLifetime, SingleView>();
            return (lifetime, (SingleView)(object)lifetime);
        }

        protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args)
        {
            if (string.Equals(targetMethod?.Name, "set_MainView", StringComparison.Ordinal))
            {
                MainView = args?[0] as Control;
                return null;
            }

            return string.Equals(targetMethod?.Name, "get_MainView", StringComparison.Ordinal) ? MainView : throw new NotSupportedException(targetMethod?.Name);
        }
    }
}
