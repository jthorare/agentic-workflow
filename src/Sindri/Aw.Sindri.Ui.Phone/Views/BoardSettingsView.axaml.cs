using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>What a board does by itself, and the way to archive it.</summary>
internal sealed partial class BoardSettingsView : UserControl
#pragma warning restore MA0182
{
    public BoardSettingsView()
    {
        InitializeComponent();
    }
}
