using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>What a person changes on a card.</summary>
internal sealed partial class CardManageView : UserControl
#pragma warning restore MA0182
{
    public CardManageView()
    {
        InitializeComponent();
    }
}
