using Avalonia.Controls;
using Aw.Sindri.Ui.Phone.Mate;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the tab frame places it in a data template, which the analyzer cannot see
/// <summary>The Mate tab. It tells the tab whether the chat and the terminal fit side by side.</summary>
internal sealed partial class PhoneMateView : UserControl
#pragma warning restore MA0182
{
    // The width from which two panes sit side by side (.agents/rules/iphone-duo.md).
    private const double Wide = 700;

    public PhoneMateView()
    {
        InitializeComponent();
        Chat.Content = new MateChatView();
        SizeChanged += (_, _) => Measured();
        DataContextChanged += (_, _) => Measured();
    }

    private void Measured()
    {
        if (Bounds.Width > 0 && DataContext is MateTab tab)
        {
            tab.IsWide = Bounds.Width >= Wide;
        }
    }
}
