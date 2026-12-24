using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Views;

/// <summary>
/// When the shell takes a key (UI spec §8): after the focused control and its parents had it, not when one of them
/// handled it, once per press, and never from another window. These pin the moment, so moving the shell's keys from
/// the window to a view can't change it.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class ShellKeyTimingTests
{
    private static readonly RawInputModifiers _command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Task<bool> OnShell(Func<ShellWindow, ShellViewModel, Task> body) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ShellKeyTimingTests).Assembly).Dispatch(async () =>
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
            var records = new InMemoryEndpointRecords();
            records.Write(A.Record());
            var shell = new ShellViewModel(records, new FakeSindriApi(), new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
            await shell.Restore(Token);
            var window = new ShellWindow { DataContext = shell };
            try
            {
                window.Show();
                _ = shell.Run(stop.Token);
                for (var i = 0; i < 300 && shell.State != ShellState.Normal; i++)
                {
                    await Task.Delay(10, Token);
                    Dispatcher.UIThread.RunJobs();
                }

                window.UpdateLayout();
                await body(window, shell);
            }
            finally
            {
                await stop.CancelAsync();
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    private static void Press(Window window, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None, string? symbol = null)
    {
        window.KeyPress(key, modifiers, physical, symbol);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task The_shell_takes_a_key_after_the_focused_control_had_it() => OnShell((window, shell) =>
    {
        var page = window.Get<Border>("Page");
        Assert.True(page.Focus(NavigationMethod.Tab));
        PageId? seenByThePage = null;
        page.AddHandler(InputElement.KeyDownEvent, (_, _) => seenByThePage = shell.CurrentPage, RoutingStrategies.Bubble);

        Press(window, Key.OemComma, PhysicalKey.Comma, _command, ",");

        Assert.Equal(PageId.Settings, shell.CurrentPage);
        Assert.True(seenByThePage is { } seen && seen != PageId.Settings, "the page had the key before the shell acted on it");
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_shell_leaves_a_key_that_a_control_already_handled() => OnShell((window, shell) =>
    {
        var page = window.Get<Border>("Page");
        Assert.True(page.Focus(NavigationMethod.Tab));
        var before = shell.CurrentPage;
        page.AddHandler(InputElement.KeyDownEvent, (_, e) => e.Handled = true, RoutingStrategies.Bubble);

        Press(window, Key.OemComma, PhysicalKey.Comma, _command, ",");
        Press(window, Key.K, PhysicalKey.K, _command, "k");

        Assert.Equal((before, false), (shell.CurrentPage, shell.Palette.IsOpen));
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_shell_takes_one_press_once() => OnShell((window, _) =>
    {
        Assert.True(window.Get<Border>("Page").Focus(NavigationMethod.Tab));

        Press(window, Key.F6, PhysicalKey.F6);

        // One step from the page is the top bar; a key taken twice would come back round to the page.
        Assert.True(window.FocusManager?.GetFocusedElement() is Visual focused && window.Get<Control>("TopBar").IsVisualAncestorOf(focused), "F6 moved one region");
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_shell_takes_no_key_from_another_window() => OnShell((window, shell) =>
    {
        var before = shell.CurrentPage;
        var dialog = new Window { Width = 300, Height = 200, Content = new TextBox() };
        try
        {
            dialog.Show(window);
            dialog.Activate();

            Press(dialog, Key.OemComma, PhysicalKey.Comma, _command, ",");
            Press(dialog, Key.K, PhysicalKey.K, _command, "k");
            Press(dialog, Key.Escape, PhysicalKey.Escape);

            Assert.Equal((before, false), (shell.CurrentPage, shell.Palette.IsOpen));
        }
        finally
        {
            dialog.Close();
        }

        return Task.CompletedTask;
    });
}
