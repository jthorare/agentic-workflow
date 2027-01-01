using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>A proof with its pictures.</summary>
internal sealed partial class CardProofView : UserControl
#pragma warning restore MA0182
{
    public CardProofView()
    {
        InitializeComponent();
    }
}
