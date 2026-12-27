using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The add box of a column (<see cref="BoardView"/>, continued).</summary>
internal sealed partial class BoardView
{
    // the form's bottom margin and the column's: the room the board's scrollbar lies over
    private const double UnderAddForm = 18;

    // the cards above the box are built as they come near, which moves it further down: it is asked for again after the layout that follows
    private const int ScrollPasses = 8;

    // why: the box opens under the column's cards and grows with a paste, so the column scrolls its button into view both times
    private void OnAddFormSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (sender is Control form && e.NewSize.Height > 0)
        {
            ShowAddForm(form, ScrollPasses);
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
