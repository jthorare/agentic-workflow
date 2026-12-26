using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Aw.Sindri.Ui.Diagnostics;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Views;

/// <summary>The platform wiring (UI spec §5, §15): close-to-tray, the tray's state and the single instance's messages.</summary>
public sealed partial class SindriApp
{
    partial void ShellOpened(IClassicDesktopStyleApplicationLifetime desktop, ShellWindow window, ShellViewModel shell)
    {
        if (Platform is not { } platform || _preferences is not { } preferences || _clock is not { } clock)
        {
            return;
        }

#pragma warning disable CA2000 // disposed by the desktop's Exit handler below
        var lifetime = new AppLifetime(window, platform.Tray, shell.Navigate, () => End(desktop, 0), () => Settle(window, preferences, shell), clock, platform.DockBadge);
#pragma warning restore CA2000
        lifetime.Quitting += (_, _) => platform.Instance.Retire();
        lifetime.Start(desktop, shell, this.TryGetFeature<IActivatableLifetime>());
        _listener?.Deliver(lifetime.Receive);
        desktop.Exit += (_, _) => lifetime.Dispose();
        WatchForFreezes(desktop, window, shell, platform, clock);
    }

    private static void WatchForFreezes(IClassicDesktopStyleApplicationLifetime desktop, ShellWindow window, ShellViewModel shell, SindriPlatform platform, TimeProvider clock)
    {
        if (platform.FreezeLine is not { } write)
        {
            return;
        }

#pragma warning disable CA2000 // disposed by the desktop's Exit handler
        var watch = new FreezeWatch(step => Dispatcher.UIThread.Post(step, DispatcherPriority.Input), () => (shell.CurrentPage.ToString(), shell.LastCommand), write, clock);
#pragma warning restore CA2000
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Visual.IsVisibleProperty)
            {
                Follow(watch, window.IsVisible);
            }
        };
        desktop.Exit += (_, _) => watch.Dispose();
        Follow(watch, window.IsVisible);
    }

    private static void Follow(FreezeWatch watch, bool shown)
    {
        if (shown)
        {
            watch.Show();
        }
        else
        {
            watch.Hide();
        }
    }

    // Before the app ends: the window's bounds go into the preferences while the window is still open, and the writes
    // still queued (Settings' too) are what the app waits for, with what was typed on the open card.
    private static Task Settle(ShellWindow window, Preferences preferences, ShellViewModel shell)
    {
        window.RememberBounds();
        return Task.WhenAll(preferences.Flush(), shell.Board.SaveOpenCard());
    }
}
