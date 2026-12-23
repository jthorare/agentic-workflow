using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: PhoneView.axaml places it in a data template, which the analyzer cannot see
/// <summary>The tabs of a connected computer. It binds and holds no logic.</summary>
internal sealed partial class HomeView : UserControl
#pragma warning restore MA0182
{
    public HomeView()
    {
        InitializeComponent();
    }
}
