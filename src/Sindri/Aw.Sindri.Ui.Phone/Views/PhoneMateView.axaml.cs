using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Mate;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The Mate tab. It tells the tab whether the chat and the terminal fit side by side.</summary>
internal sealed partial class PhoneMateView : UserControl
{
    // The width from which two panes sit side by side (.agents/rules/iphone-duo.md).
    private const double Wide = 700;

    // How many times the height of its text the page has to be before chips stand over the chat: at the largest text they would leave it no room.
    private const double Roomy = 18;

    private (Button Button, double Top)? _tapped;
    private readonly Finger _finger;
    private readonly ChatView _chat = new();

    public PhoneMateView()
    {
        InitializeComponent();
        _finger = new Finger(Typing);
        Chat.Content = _chat;
        DataContextChanged += (_, _) => _chat.Host = DataContext as MateTab;
        AddHandler(GotFocusEvent, (_, _) => Typing());
        AddHandler(LostFocusEvent, (_, _) => Typing());
        DataContextChanged += (_, _) => Serve(DataContext as MateTab);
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
        _finger.Watch(TopLevel.GetTopLevel(this));
        Serve(DataContext as MateTab);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _finger.Stop();
        Serve(tab: null);
        base.OnDetachedFromVisualTree(e);
    }

    // why: the page must not move under a finger that is tapping a button, see Finger
    private void Typing()
    {
        if (DataContext is MateTab tab)
        {
            // why: the whole window is listened to, so a box of another page reaches this too
            var box = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as TextBox;
            var typing = box is not null && this.IsVisualAncestorOf(box);
            tab.IsTypingInChat = box is not null && Chat.IsVisualAncestorOf(box);
            tab.IsTyping = typing || (tab.IsTyping && _finger.IsDown);
        }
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
        if (Bounds.Width > 0 && DataContext is MateTab tab)
        {
            tab.IsWide = Bounds.Width >= Wide;
            tab.HasRoom = !this.TryFindResource("Phone.Size.Text", out var size) || size is not double text || Bounds.Height >= Roomy * text;
        }
    }
}
