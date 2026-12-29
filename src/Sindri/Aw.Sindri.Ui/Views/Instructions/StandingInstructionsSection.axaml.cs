using System.ComponentModel;
using Avalonia.Controls;
using Aw.Sindri.Ui.ViewModels.Instructions;

namespace Aw.Sindri.Ui.Views.Instructions;

/// <summary>Settings' standing instructions: bindings, and a new editor for the board that is chosen, so its undo history is its own.</summary>
internal sealed partial class StandingInstructionsSection : UserControl
{
    private StandingInstructionsViewModel? _card;

    public StandingInstructionsSection()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _card?.PropertyChanged -= OnCardChanged;
        _card = DataContext as StandingInstructionsViewModel;
        _card?.PropertyChanged += OnCardChanged;
        ShowBoard();
    }

    private void OnCardChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(StandingInstructionsViewModel.Board), StringComparison.Ordinal))
        {
            ShowBoard();
        }
    }

    private void ShowBoard()
    {
        var board = _card?.Board;
        if (!ReferenceEquals(StandingBoardSlot.Child?.DataContext, board))
        {
            StandingBoardSlot.Child = board is null ? null : new StandingTextEditor { Name = "StandingBoard", DataContext = board };
        }
    }
}
