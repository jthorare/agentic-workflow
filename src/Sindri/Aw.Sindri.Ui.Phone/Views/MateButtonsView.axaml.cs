using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: XAML and the list of tabs make it, which the analyzer cannot see
/// <summary>The buttons of the Mate tab. It binds and holds no logic.</summary>
internal sealed partial class MateButtonsView : UserControl
#pragma warning restore MA0182
{
    public MateButtonsView()
    {
        InitializeComponent();
    }
}
