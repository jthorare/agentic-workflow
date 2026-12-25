using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>The top level that shows the shell (<see cref="ShellView"/>, continued): its keys, its focus manager, and when it opened.</summary>
internal sealed partial class ShellView
{
    // The top level the view is in (the shell window on a desktop, the one view's on a phone), while it is in one.
    private TopLevel? _host;

    private IFocusManager? FocusManager => (_host ?? TopLevel.GetTopLevel(this))?.FocusManager;

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Host(TopLevel.GetTopLevel(this));
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Host(host: null);
        base.OnDetachedFromVisualTree(e);
    }

    // The shell's keys are its top level's (§8): a key pressed with focus on nothing reaches the top level and never this view, so the view listens on
    // the way down there too (OnHostKey). A view taken out of its top level and put back (a phone does that) listens once: the old one is let go first.
    private void Host(TopLevel? host)
    {
        if (ReferenceEquals(_host, host))
        {
            return;
        }

        _host?.RemoveHandler(KeyDownEvent, OnHostKey);
        _host?.RemoveHandler(KeyUpEvent, ReleaseKey);
        _host?.RemoveHandler(PointerPressedEvent, OnPointerPress);
        WatchWindow(_host as Window, on: false);
        _host = host;
        _host?.AddHandler(KeyDownEvent, OnHostKey, RoutingStrategies.Tunnel);
        _host?.AddHandler(KeyUpEvent, ReleaseKey, RoutingStrategies.Tunnel, handledEventsToo: true);
        _host?.AddHandler(PointerPressedEvent, OnPointerPress, RoutingStrategies.Tunnel);
        WatchWindow(_host as Window, on: true);
        if (_host is not null and not ShellWindow)
        {
            HostOpened();   // the shell window says when it opened; any other top level shows the view as soon as it holds it
        }
    }

    // Every key, before the focused control has it. One aimed at the top level itself (focus on nothing) never comes to the view, so it is taken here; any other
    // key is taken in OnKeyDown, after the focused control and its parents had it, and not when one of them handled it.
    private void OnHostKey(object? sender, KeyEventArgs e)
    {
        _keyboardSeen = true;
        NoteNavigationKey(e);
        if (e.Source is Visual aimed && aimed.IsVisualAncestorOf(this))
        {
            TakeKey(e);
        }
    }

    /// <summary>The top level that shows the view is open: focus lands on the page when nothing has it.</summary>
    internal void HostOpened() =>

        // A relaunch restores the last page before the window exists, so no page change lands focus on its region: do it once the window is open.
        Dispatcher.UIThread.Post(() =>
        {
            // A sheet a deep link opened meanwhile (IsSheetOpen: the shell is not connected yet, so IsSheetShown is still false) has its own focus rule (FocusOpenedSheet).
            if (_host is not null && !HasRealFocus && Shell is not { IsSheetOpen: true })
            {
                LandOnPage();
            }
        }, DispatcherPriority.Loaded);
}
