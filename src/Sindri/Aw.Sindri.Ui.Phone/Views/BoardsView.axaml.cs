using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data.Converters;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The Boards tab.</summary>
internal sealed partial class BoardsView : UserControl
{
    /// <summary>Gets the room around a card: beside the list, the list gives the left side.</summary>
    public static IValueConverter Edges { get; } = new FuncValueConverter<bool, Thickness>(static page => new(page ? 16 : 0, 0, 16, 16));

    public BoardsView()
    {
        InitializeComponent();
        Beside.ItemTemplate = new FuncDataTemplate<PhoneBoardCard>(static (_, _) => new CardView());
        PickList.Follow(this, Rows.RowList, Side, Beside, () => (DataContext as BoardsViewModel)?.Panes);
    }
}
