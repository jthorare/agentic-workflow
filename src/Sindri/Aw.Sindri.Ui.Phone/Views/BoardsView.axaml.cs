using Avalonia.Controls;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The Boards tab.</summary>
internal sealed partial class BoardsView : UserControl
{
    public BoardsView()
    {
        InitializeComponent();
        PickList.Follow(this, Stacked, Side, Beside, () => (DataContext as BoardsViewModel)?.Panes);
    }
}
