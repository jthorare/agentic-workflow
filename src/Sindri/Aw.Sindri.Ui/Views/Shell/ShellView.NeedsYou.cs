using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.NeedsYou;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>Focus on Home's Needs-you rows (<see cref="ShellView"/>, continued; UI spec §11.2): the selection is the focus, and focus is never lost.</summary>
internal sealed partial class ShellView
{
    private string? _needsYouSelected;

    private void ListenNeedsYou(ShellViewModel shell, bool on)
    {
        if (on)
        {
            shell.NeedsYou.FocusRequested += OnNeedsYouFocus;
            shell.HomeFocusRequested += OnHomeFocus;
            shell.SettingFilterRequested += OnSettingFilter;
            shell.NeedsYou.PropertyChanged += OnNeedsYouChanged;
            shell.NeedsYou.PropertyChanged += OnNewRowsChanged;
            shell.NeedsYou.Seen.PropertyChanged += OnSeenChanged;
        }
        else
        {
            shell.NeedsYou.FocusRequested -= OnNeedsYouFocus;
            shell.HomeFocusRequested -= OnHomeFocus;
            shell.SettingFilterRequested -= OnSettingFilter;
            shell.NeedsYou.PropertyChanged -= OnNeedsYouChanged;
            shell.NeedsYou.PropertyChanged -= OnNewRowsChanged;
            shell.NeedsYou.Seen.PropertyChanged -= OnSeenChanged;
        }
    }

    // The From elsewhere line's Needs you part: focus goes to the first row. G T and the palette's Todo row: the Todo panel's first row.
    private void OnHomeFocus(object? sender, HomeFocusRequestedEventArgs request)
    {
        if (request.Target == HomeFocusTarget.Todo)
        {
            Dispatcher.UIThread.Post(FocusTodoPanel, DispatcherPriority.Loaded);
        }
        else if (request.Target == HomeFocusTarget.NeedsYou && Shell?.NeedsYou.Rows is { Count: > 0 } rows)
        {
            var id = rows[0].Id;
            Dispatcher.UIThread.Post(() => FocusNeedsYouRow(id), DispatcherPriority.Loaded);
        }
    }

    // Esc closed a row's sheet: focus goes back to the row it was opened from.
    private void OnNeedsYouFocus(object? sender, NeedsYouRowEventArgs request) =>
        Dispatcher.UIThread.Post(() => FocusNeedsYouRow(request.RowId), DispatcherPriority.Loaded);

    // J / K (or the row after a cleared one) moved the selection: the row's frame takes focus, on the keyboard's ring. A refresh that
    // cleared the selected row moves the selection on its own: focus follows only if it was in that row, or is lost by now, never
    // when the user is in the search field, the top bar or Mark all seen (§3.3, §5).
    private void OnNeedsYouChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!string.Equals(e.PropertyName, nameof(NeedsYouViewModel.SelectedId), StringComparison.Ordinal))
        {
            return;
        }

        // No row left to select (the last one cleared): focus still goes somewhere (the page region).
        var id = Shell?.NeedsYou.SelectedId;
        var follows = FocusFollowsSelection(id);
        Dispatcher.UIThread.Post(() =>
        {
            if (SelectionMovedOn(id))
            {
                return;   // the selection moved on before this ran: a stale job would focus its row, select it again and post another, two such jobs ping-pong forever
            }

            if (follows || !HasUsableFocus)
            {
                (id is null ? KeepFocus : (Action)(() => FocusNeedsYouRow(id)))();
            }
        }, DispatcherPriority.Loaded);
    }

    // Read when the selection changes: focus follows when the user moved it, or when it is lost already (the cleared row was removed
    // under it), or was still in the row the selection left. Focus anywhere else stays where it is.
    private bool FocusFollowsSelection(string? id)
    {
        var leftBehind = _needsYouSelected;
        _needsYouSelected = id;
        return Shell?.NeedsYou.SelectionMovedOnItsOwn != true || FocusManager?.GetFocusedElement() is not Visual focused || IsInRow(focused, leftBehind);
    }

    private static bool IsInRow(Visual focused, string? rowId) =>
        focused.GetSelfAndVisualAncestors().OfType<NeedsYouRow>().Any(r => string.Equals(r.RowId, rowId, StringComparison.Ordinal));

    // Mark all read goes with the last "new" word (pressed, or the rows were looked at): a focus on it moves on.
    private void OnNewRowsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(NeedsYouViewModel.HasNewRows), StringComparison.Ordinal) && Shell?.NeedsYou.HasNewRows == false)
        {
            Dispatcher.UIThread.Post(KeepFocus, DispatcherPriority.Loaded);
        }
    }

    // The Undo offer ends (pressed, or the undo window ends): a focus on its button moves on.
    private void OnSeenChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(NeedsYouSeenViewModel.UndoOffered), StringComparison.Ordinal) && Shell?.NeedsYou.Seen.UndoOffered == false)
        {
            Dispatcher.UIThread.Post(KeepFocus, DispatcherPriority.Loaded);
        }
    }

    // Esc closes the sheet over the page first, then the inbox (back to Home).
    private static bool EscapeSheetOrInbox(ShellViewModel shell)
    {
        if (shell.IsSheetShown)
        {
            return EscapeSheet(shell);
        }

        if (shell.IsNeedsYouInbox && shell.Inbox.Bar.HasOpenQuestion)
        {
            shell.Inbox.Bar.Cancel();   // the reason box, the drop question or "Approve?" closes first
            return true;
        }

        return shell.LeaveNeedsYouInbox();
    }

    // Esc over a sheet: the sheet's own question or Add several closes first; a page or pin sheet asks before changes go.
    private static bool EscapeSheet(ShellViewModel shell)
    {
        if (shell.IsProjectSheet && shell.ProjectSheet.Escape())
        {
            return true;   // the Remove question closes first, as Keep
        }

        if (EscapeSheetWithQuestion(shell) is { } answered)
        {
            return answered;
        }

        if (shell.IsPinSheet && shell.EscapePinSeveral())
        {
            return true;   // Add several closes without writing
        }

        shell.CloseSheet();
        return true;
    }

    // The Context page's sheets that ask before they go: a question answers first, changes ask before the sheet goes. Null when the open sheet isn't one of them.
    private static bool? EscapeSheetWithQuestion(ShellViewModel shell)
    {
        if (shell.IsIssueSheet)
        {
            return shell.IssueSheet.Escape() ? true : null;   // unsaved edits ask first; none: the sheet closes
        }

        if (shell.IsPageSheet && shell.ActivePageSheet is { } pageSheet)
        {
            return pageSheet.Escape();
        }

        if (shell.IsAddSeveralPages && shell.ActiveAddSeveralPages is { } several)
        {
            return several.Escape();
        }

        return shell.IsPinSheet && shell.ActivePinSheet is { } pinSheet ? pinSheet.Escape() : null;
    }

    // The inbox opened or closed: focus goes to the selected row, on the inbox or back on Home, so it is never lost.
    private void FollowInbox()
    {
        var selected = Shell?.NeedsYou.SelectedId;
        Dispatcher.UIThread.Post(() =>
        {
            if (!SelectionMovedOn(selected))   // a row picked since is the one that takes focus, not the one the inbox opened on
            {
                (selected is null ? KeepFocus : (Action)(() => FocusNeedsYouRow(selected)))();
            }
        }, DispatcherPriority.Loaded);
    }

    // True when a focus job was queued for a row that is no longer the selected one.
    private bool SelectionMovedOn(string? queuedFor) =>
        queuedFor is not null && !string.Equals(queuedFor, Shell?.NeedsYou.SelectedId, StringComparison.Ordinal);

    private void FocusNeedsYouRow(string rowId)
    {
        if (Shell?.IsNeedsYouInbox == true)
        {
            if (Built<NeedsYouPage>("NeedsYouInboxPage")?.FocusRow(rowId) != true)
            {
                KeepFocus();   // the row is not drawn: focus still goes somewhere
            }

            return;
        }

        var row = this.Get<Border>("Page").GetVisualDescendants().OfType<NeedsYouRow>()
            .FirstOrDefault(r => r.IsEffectivelyVisible && string.Equals(r.RowId, rowId, StringComparison.Ordinal));
        if (row?.IsKeyboardFocusWithin == true)
        {
            return;   // focus is already in the row (a click on its title or a control): it stays where it is
        }

        var frame = Usable(row?.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => string.Equals(b.Name, "RowFrame", StringComparison.Ordinal)));
        if (frame is null)
        {
            KeepFocus();   // the row is not drawn, or the sheet covers the page and its frame can't take focus: focus still goes somewhere
            return;
        }

        _ = frame.Focus(NavigationMethod.Tab);
    }
}
