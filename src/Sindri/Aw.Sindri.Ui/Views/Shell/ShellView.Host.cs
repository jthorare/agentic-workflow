using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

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

    // The shell's keys are its top level's (§8): a key pressed with focus on nothing reaches the top level and never this view. The handler
    // runs after the focused control and its parents had the key, and not for a key one of them handled. A view taken out of its top level
    // and put back (a phone does that) listens once: the old top level is let go first.
    private void Host(TopLevel? host)
    {
        if (ReferenceEquals(_host, host))
        {
            return;
        }

        _host?.RemoveHandler(KeyDownEvent, OnHostKeyDown);
        WatchWindow(_host as Window, on: false);
        _host = host;
        _host?.AddHandler(KeyDownEvent, OnHostKeyDown);
        WatchWindow(_host as Window, on: true);
        if (_host is not null and not ShellWindow)
        {
            HostOpened();   // the shell window says when it opened; any other top level shows the view as soon as it holds it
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
