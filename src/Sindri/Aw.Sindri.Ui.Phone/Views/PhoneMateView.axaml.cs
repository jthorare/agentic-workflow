using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the tab frame places it in a data template, which the analyzer cannot see
/// <summary>The Mate tab.</summary>
internal sealed partial class PhoneMateView : UserControl
#pragma warning restore MA0182
{
    public PhoneMateView()
    {
        InitializeComponent();
    }
}
