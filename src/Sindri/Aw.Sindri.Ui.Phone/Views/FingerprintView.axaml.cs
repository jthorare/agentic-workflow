using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: PhoneView.axaml places it in a data template, which the analyzer cannot see
/// <summary>The question about the computer's fingerprint. It binds and holds no logic.</summary>
internal sealed partial class FingerprintView : UserControl
#pragma warning restore MA0182
{
    public FingerprintView()
    {
        InitializeComponent();
    }
}
