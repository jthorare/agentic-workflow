using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>The columns of a board side by side, on the open phone.</summary>
internal sealed partial class BoardKanbanView : UserControl
#pragma warning restore MA0182
{
    public BoardKanbanView()
    {
        InitializeComponent();
    }
}
