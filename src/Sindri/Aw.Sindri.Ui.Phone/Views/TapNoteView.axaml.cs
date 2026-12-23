using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the two tabs' markup places it, which the analyzer cannot see
/// <summary>Why the last tap didn't count, under the cards and over the tab bar. It binds and holds no logic.</summary>
internal sealed partial class TapNoteView : UserControl
#pragma warning restore MA0182
{
    public TapNoteView()
    {
        InitializeComponent();
    }
}
