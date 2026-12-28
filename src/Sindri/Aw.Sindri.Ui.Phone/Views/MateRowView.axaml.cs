using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: XAML and the list of tabs make it, which the analyzer cannot see
/// <summary>The Mate's buttons in the computer's row. It binds and holds no logic.</summary>
internal sealed partial class MateRowView : UserControl
#pragma warning restore MA0182
{
    public MateRowView()
    {
        InitializeComponent();
    }
}
