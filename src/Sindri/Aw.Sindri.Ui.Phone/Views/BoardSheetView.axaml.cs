using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>What lies in a sheet over the board: what the last tap did or didn't do, then the sheet's own part.</summary>
internal sealed partial class BoardSheetView : UserControl
#pragma warning restore MA0182
{
    public BoardSheetView()
    {
        InitializeComponent();
    }
}
