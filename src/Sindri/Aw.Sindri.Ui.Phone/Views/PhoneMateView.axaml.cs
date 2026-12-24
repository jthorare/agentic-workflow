using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Mate;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The Mate tab. It tells the tab whether the chat and the terminal fit side by side.</summary>
internal sealed partial class PhoneMateView : UserControl
{
    // The width from which two panes sit side by side (.agents/rules/iphone-duo.md).
    private const double Wide = 700;

    private bool _held;
    private (Button Button, double Top)? _tapped;
    private TopLevel? _window;

    public PhoneMateView()
    {
        InitializeComponent();
        Chat.Content = new MateChatView();
        AddHandler(GotFocusEvent, (_, _) => Typing());
        AddHandler(LostFocusEvent, (_, _) => Typing());
        SizeChanged += (_, _) => Measured();
        DataContextChanged += (_, _) => Measured();
        Head.AddHandler(Button.ClickEvent, OnHeadClick);
        Head.AddHandler(PointerPressedEvent, (_, _) => _tapped = null, RoutingStrategies.Tunnel);
        Head.LayoutUpdated += (_, _) => KeepPlace();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // why: the Mate's buttons stand outside this view, in the computer's row, and a touch on them counts too
        _window = TopLevel.GetTopLevel(this);
        _window?.AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        _window?.AddHandler(PointerReleasedEvent, OnReleased, handledEventsToo: true);
        _window?.AddHandler(PointerCaptureLostEvent, OnCancelled, handledEventsToo: true);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _window?.RemoveHandler(PointerPressedEvent, OnPressed);
        _window?.RemoveHandler(PointerReleasedEvent, OnReleased);
        _window?.RemoveHandler(PointerCaptureLostEvent, OnCancelled);
        base.OnDetachedFromVisualTree(e);
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e) => _held = true;

    private void OnReleased(object? sender, PointerReleasedEventArgs e) => LetGo();

    private void OnCancelled(object? sender, PointerCaptureLostEventArgs e) => LetGo();

    // why: a tap on a button takes the focus before it clicks, so the page must not move until the finger is up
    private void Typing()
    {
        if (DataContext is MateTab tab)
        {
            // why: the whole window is listened to, so a box of another page reaches this too
            var typing = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox box && this.IsVisualAncestorOf(box);
            tab.IsTyping = typing || (tab.IsTyping && _held);
        }
    }

    private void LetGo()
    {
        _held = false;
        // why: after the click that this release makes
        Dispatcher.UIThread.Post(Typing);
    }

    // why: only a page that scrolls has a place to lose; the click comes before the command changes the page
    private void OnHeadClick(object? sender, RoutedEventArgs e) =>
        _tapped = e.Source is Button button && Head.Extent.Height > Head.Viewport.Height && button.TranslatePoint(default, Head) is { } at ? (button, at.Y) : null;

    // why: "Checking…" is shorter than what it replaces, so the page would jump to its top, and the answer would leave it there. The button
    // that was tapped stays where the finger found it, until the look ends or a person moves the page.
    private void KeepPlace()
    {
        if (_tapped is not { } tapped)
        {
            return;
        }

        if (DataContext is not MateTab tab || !tapped.Button.IsEffectivelyVisible || tapped.Button.TranslatePoint(default, Head) is not { } now)
        {
            _tapped = null;
            return;
        }

        var top = Math.Clamp(Head.Offset.Y + now.Y - tapped.Top, 0, Math.Max(0, Head.Extent.Height - Head.Viewport.Height));
        if (Math.Abs(top - Head.Offset.Y) > 0.5)
        {
            Head.Offset = new Vector(Head.Offset.X, top);
        }
        else if (!tab.Mate.IsChecking)
        {
            _tapped = null;
        }
    }

    private void Measured()
    {
        // why: the grid's row asks the head how tall it wants to be, and only a limit makes it scroll there
        Head.MaxHeight = Bounds.Height > 0 ? Bounds.Height : double.PositiveInfinity;
        if (Bounds.Width > 0 && DataContext is MateTab tab)
        {
            tab.IsWide = Bounds.Width >= Wide;
        }
    }
}
