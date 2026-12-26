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
    private IActivatableLifetime? _earlyActivatable;
    private ActivatedEventArgs? _earlyActivation;

    partial void WatchEarlyActivation(IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (this.TryGetFeature<IActivatableLifetime>() is not { } activatable)
        {
            return;
        }

        _earlyActivatable = activatable;
        activatable.Activated += OnEarlyActivated;
        desktop.Exit += (_, _) => DetachEarlyActivation();
    }

    private void OnEarlyActivated(object? sender, ActivatedEventArgs e)
    {
        if (e.Kind == ActivationKind.Reopen || e is ProtocolActivatedEventArgs)
        {
            _earlyActivation = e;
        }
    }

    private void DetachEarlyActivation()
    {
        if (_earlyActivatable is { } activatable)
        {
            activatable.Activated -= OnEarlyActivated;
            _earlyActivatable = null;
        }
    }

    partial void ShellOpened(IClassicDesktopStyleApplicationLifetime desktop, ShellWindow window, ShellViewModel shell)
    {
        if (Platform is not { } platform || _preferences is not { } preferences || _clock is not { } clock)
        {
            return;
        }

        var activatable = _earlyActivatable ?? this.TryGetFeature<IActivatableLifetime>();
        var early = _earlyActivation;
        _earlyActivation = null;
        DetachEarlyActivation();

#pragma warning disable CA2000 // disposed by the desktop's Exit handler below
        var lifetime = new AppLifetime(window, platform.Tray, shell.Navigate, () => End(desktop, 0), () => Settle(window, preferences, shell), clock, platform.DockBadge);
#pragma warning restore CA2000
        lifetime.Quitting += (_, _) => platform.Instance.Retire();
        lifetime.Start(desktop, shell, activatable is null ? null : new AvaloniaActivationSource(activatable));
        ApplyColdLaunchArgs(desktop.Args, lifetime);
        if (early is not null)
        {
            lifetime.HandleActivation(early);
        }

        _listener?.Deliver(lifetime.Receive);
        desktop.Exit += (_, _) => lifetime.Dispose();
        WatchForFreezes(desktop, window, shell, platform, clock);
    }

    // Linux .desktop launches pass '%u' as a CLI argument; forward a single sindri:// deep link on cold start too.
    internal static void ApplyColdLaunchArgs(string[]? args, AppLifetime lifetime)
    {
        if (args is [var only] && InstanceMessages.TryStripScheme(only, out var target) && target.Length > 0)
        {
            lifetime.Receive(target);
        }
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
