using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: PhoneView.axaml constructs this data template
internal sealed partial class SiriShortcutsSheet : UserControl
#pragma warning restore MA0182
{
    public SiriShortcutsSheet()
    {
        InitializeComponent();
    }
}
