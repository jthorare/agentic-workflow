using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data.Converters;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The Boards tab.</summary>
internal sealed partial class BoardsView : UserControl
{
    /// <summary>Gets the room around a card: beside the list, the list gives the left side.</summary>
    public static IValueConverter Edges { get; } = new FuncValueConverter<bool, Thickness>(static page => new(page ? 16 : 0, 0, 16, 32));

    /// <summary>Gets how high the pills over both sides, or the lines under the list, may be, from the height around them: what leaves the list its least, and never less than one button.</summary>
    public static IValueConverter PillRoom { get; } = new FuncValueConverter<double, double>(static height => Math.Max(44, height - FirstThenRest.Least));

    public BoardsView()
    {
        InitializeComponent();
        Beside.ItemTemplate = new FuncDataTemplate<PhoneBoardCard>(static (_, _) => new CardView());
        PickList.Follow(this, new PickListParts(Rows.RowList, Rows.RowList, Side, Beside), () => (DataContext as BoardsViewModel)?.Panes);
    }
}
