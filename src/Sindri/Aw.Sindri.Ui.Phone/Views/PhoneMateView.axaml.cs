using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Mate;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The Mate tab. It tells the tab whether the chat and the terminal fit side by side.</summary>
internal sealed partial class PhoneMateView : UserControl
{
    // The width from which two panes sit side by side (.agents/rules/iphone-duo.md).
    private const double Wide = 700;

    private bool _held;

    public PhoneMateView()
    {
        InitializeComponent();
        Chat.Content = new MateChatView();
        AddHandler(GotFocusEvent, (_, _) => Typing());
        AddHandler(LostFocusEvent, (_, _) => Typing());
        AddHandler(PointerPressedEvent, (_, _) => _held = true, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, (_, _) => LetGo(), handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, (_, _) => LetGo(), handledEventsToo: true);
        SizeChanged += (_, _) => Measured();
        DataContextChanged += (_, _) => Measured();
    }

    // why: a tap on a button takes the focus before it clicks, so the page must not move until the finger is up
    private void Typing()
    {
        if (DataContext is MateTab tab)
        {
            var typing = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox;
            tab.IsTyping = typing || (tab.IsTyping && _held);
        }
    }

    private void LetGo()
    {
        _held = false;
        // why: after the click that this release makes
        Dispatcher.UIThread.Post(Typing);
    }

    private void Measured()
    {
        if (Bounds.Width > 0 && DataContext is MateTab tab)
        {
            tab.IsWide = Bounds.Width >= Wide;
        }
    }
}
