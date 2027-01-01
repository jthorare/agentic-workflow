using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>What a card's page says about its run, its pull request, its subtasks and its details.</summary>
internal sealed partial class CardFactsView : UserControl
#pragma warning restore MA0182
{
    public CardFactsView()
    {
        InitializeComponent();
    }
}
