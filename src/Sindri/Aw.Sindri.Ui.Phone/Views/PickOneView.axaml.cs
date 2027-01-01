using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>A choice of one out of a few words, as a row of pills.</summary>
internal sealed partial class PickOneView : UserControl
#pragma warning restore MA0182
{
    public PickOneView()
    {
        InitializeComponent();
    }
}
