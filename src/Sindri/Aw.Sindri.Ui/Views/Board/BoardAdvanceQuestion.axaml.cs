using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The question a card asks before it advances into a done column, on the card and in its detail panel.</summary>
internal sealed partial class BoardAdvanceQuestion : UserControl
{
    public BoardAdvanceQuestion()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape)
        {
            e.Handled = true;
            Keep();
        }
    }

    private void OnKeep(object? sender, RoutedEventArgs e) => Keep();

    // the buttons go with the question, so the focus goes back to the card, or to the panel's action button
    private void Keep()
    {
        var back = this.GetVisualAncestors().OfType<Border>().FirstOrDefault(static b => b.Focusable) as Control
            ?? this.GetVisualAncestors().OfType<BoardCardDetailPanel>().FirstOrDefault()?.AdvanceButton;
        (DataContext as BoardCardViewModel)?.KeepColumn();
        _ = back?.Focus(NavigationMethod.Tab);
    }

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnConfirm(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardCardViewModel card)
        {
            return;
        }

        // why: the move takes this control off the board, so both are looked up before it
        var (board, panel) = (this.FindAncestorOfType<BoardView>(), this.FindAncestorOfType<BoardCardDetailPanel>());
        await card.ConfirmAdvanceAsync(CancellationToken.None).ConfigureAwait(true);
        if (board?.FocusCard(card) != true)
        {
            _ = panel?.DetailCloseButton.Focus(NavigationMethod.Tab);
        }
    }
#pragma warning restore MA0155
}
