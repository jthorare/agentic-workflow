using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Views.Linear;

// The keyboard focus on an issue row: which row holds it, and where it goes when that row goes.
internal sealed partial class LinearWorkView
{
    private Control? _held;   // the row that last took the focus
    private string? _heldKey;
    private NavigationMethod _heldMethod;
    private string? _owed;   // the issue whose row went while the focus was outside this view, as behind its sheet

    // why: a row goes when its issue moves between the list and the card, or a read replaces it; the keyboard focus it held then goes to the issue's row where it is drawn now
    private void Hold(Control row, string key, NavigationMethod method)
    {
        _held?.DetachedFromVisualTree -= OnHeldRowGone;
        (_held, _heldKey, _heldMethod) = (row, key, method);
        row.DetachedFromVisualTree += OnHeldRowGone;
    }

    private void OnHeldRowGone(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is Control gone && _heldKey is { } key)
        {
            Dispatcher.UIThread.Post(() => Refocus(gone, key), DispatcherPriority.Loaded);
        }
    }

    // someone who moved on to another control of the view keeps their place; outside it (the sheet) the row is owed until the focus falls to the page
    private void Refocus(Control gone, string key)
    {
        if (_top is not { } top || !ReferenceEquals(_held, gone))
        {
            return;
        }

        var now = top.FocusManager?.GetFocusedElement();
        if (now is null or TopLevel || (now is Visual visual && TopLevel.GetTopLevel(visual) is null))
        {
            FocusRow(key, _heldMethod, keepPlace: true);
        }
        else if (now is Visual other && !this.IsVisualAncestorOf(other))
        {
            _owed = key;
        }
    }

    // why: the shell gives a closed sheet's focus to the page region when the control that opened it is gone
    private void OnFocusMoved(object? sender, FocusChangedEventArgs e)
    {
        if (_owed is not { } key || e.Source is not Visual at)
        {
            return;
        }

        if (this.IsVisualAncestorOf(at))
        {
            _owed = null;
        }
        else if (at.IsVisualAncestorOf(this))
        {
            _owed = null;
            Dispatcher.UIThread.Post(() => FocusRow(key, _heldMethod, keepPlace: true), DispatcherPriority.Loaded);
        }
    }

    // Focus arriving on a row (a click, Tab) selects it, as in the queue.
    private void OnRowFocused(object? sender, FocusChangedEventArgs e)
    {
        if (sender is Control { DataContext: { } row } control && KeyOf(row) is { } key)
        {
            Work?.Select(key);
            Hold(control, key, e.NavigationMethod);
        }
    }

    private static string? KeyOf(object row) => row switch
    {
        LinearIssueRowViewModel listed => listed.Key,
        LinearSinceRowViewModel changed => changed.Key,
        _ => null,
    };

    // A list row's title button, or the card's row, takes the focus. A row that only moved keeps the page where it is (keepPlace), and the focus the way it came: no ring after a click.
    private void FocusRow(string key, NavigationMethod method, bool keepPlace)
    {
        var button = this.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.IsEffectivelyVisible && IsRowButton(b) && b.DataContext is { } row && string.Equals(KeyOf(row), key, StringComparison.Ordinal));
        if (button is null)
        {
            return;
        }

        List<(ScrollViewer Scroller, Vector Offset)> places = keepPlace ? [.. button.GetVisualAncestors().OfType<ScrollViewer>().Select(static s => (s, s.Offset))] : [];
        _ = button.Focus(method);
        foreach (var (scroller, offset) in places)
        {
            scroller.Offset = offset;
        }
    }

    private static bool IsRowButton(Button button) =>
        string.Equals(button.Name, "LinearRowTitle", StringComparison.Ordinal) || string.Equals(button.Name, "LinearSinceRowOpen", StringComparison.Ordinal);
}
