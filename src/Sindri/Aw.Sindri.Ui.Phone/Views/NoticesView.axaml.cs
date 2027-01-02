using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: PhoneView.axaml places it in a data template, which the analyzer cannot see
/// <summary>The notifications switch. It binds and holds no logic.</summary>
internal sealed partial class NoticesView : UserControl
#pragma warning restore MA0182
{
    public NoticesView()
    {
        InitializeComponent();
    }
}
