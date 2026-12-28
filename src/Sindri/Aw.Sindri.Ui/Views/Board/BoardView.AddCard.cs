using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The add box of a column (<see cref="BoardView"/>, continued).</summary>
internal sealed partial class BoardView
{
    // the form's bottom margin and the column's: the room the board's scrollbar lies over
    private const double UnderAddForm = 18;

    // the cards above the box are built as they come near, which moves it further down: it is asked for again after the layout that follows
    private const int ScrollPasses = 8;

    private void OnBeginAddCard(object? sender, RoutedEventArgs e)
    {
        if (Column(sender) is { } column && Hub is { } hub)
        {
            _ = hub.BeginAddCard(column, CancellationToken.None);   // the form opens at once; its list of agents follows
        }

        // why: the button hides with the focus on it, and letters typed on the page are the app's shortcuts
        var box = (sender as Visual)?.GetVisualParent()?.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(static t => string.Equals(t.Name, "BoardAddCardBox", StringComparison.Ordinal));
        _ = box?.Focus();
    }

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnAddAndStart(object? sender, RoutedEventArgs e)
    {
        if (Column(sender) is { } col && Hub is { } hub)
        {
            await hub.AddAndStartCard(col, CancellationToken.None).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155

    // why: the box opens under the column's cards and grows with a paste, so the column scrolls its button into view both times
    private void OnAddFormSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (sender is Control form && e.NewSize.Height > 0)
        {
            ShowAddForm(form, ScrollPasses);
            OnAddKeysAsked(this, EventArgs.Empty);   // posted: a page that is landed on takes the focus after this layout
        }
    }

    // why: a form opened again at the same size raises no size change
    private void OnAddFormPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (sender is Control form && e.Property == IsVisibleProperty && form.IsVisible)
        {
            ShowAddForm(form, ScrollPasses);
        }
    }

    private static void ShowAddForm(Control form, int passes) => Dispatcher.UIThread.Post(
        () =>
        {
            form.BringIntoView(new Rect(0, 0, form.Bounds.Width, form.Bounds.Height + UnderAddForm));
            if (passes > 1)
            {
                ShowAddForm(form, passes - 1);
            }
        },
        DispatcherPriority.Loaded);
}
