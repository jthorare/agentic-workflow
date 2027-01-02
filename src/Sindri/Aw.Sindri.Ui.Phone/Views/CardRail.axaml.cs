using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>The four steps of a card's life.</summary>
internal sealed partial class CardRail : UserControl
#pragma warning restore MA0182
{
    public CardRail()
    {
        InitializeComponent();
    }
}
