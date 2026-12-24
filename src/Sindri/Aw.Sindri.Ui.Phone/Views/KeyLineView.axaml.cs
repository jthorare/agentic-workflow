using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: PhoneView.axaml places it in a data template, which the analyzer cannot see
/// <summary>The phone's key line, to put on the computer by hand. It binds and holds no logic.</summary>
internal sealed partial class KeyLineView : UserControl
#pragma warning restore MA0182
{
    public KeyLineView()
    {
        InitializeComponent();
    }
}
