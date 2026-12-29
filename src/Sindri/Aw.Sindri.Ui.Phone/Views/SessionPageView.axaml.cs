using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.SessionPage;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The page of one session. It tells its model whether chat and terminal fit side by side, and whether somebody types.</summary>
internal sealed partial class SessionPageView : UserControl
{
    // The width from which two panes sit side by side (.agents/rules/iphone-duo.md).
    private const double Wide = 700;

    private readonly Finger _finger;

    public SessionPageView()
    {
        InitializeComponent();
        _finger = new Finger(Typing);
        var chat = new ChatView();
        Chat.Content = chat;
        DataContextChanged += (_, _) =>
        {
            chat.Host = DataContext as SessionTab;
            InvalidateMeasure();
        };
        AddHandler(GotFocusEvent, (_, _) => Typing());
        AddHandler(LostFocusEvent, (_, _) => Typing());
    }

    // why: before the panes are measured. Learned afterwards, the chat is laid out once at the whole width, and its rows far from the end keep it
    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        if (double.IsFinite(availableSize.Width) && DataContext is SessionTab tab && tab.IsWide != (availableSize.Width >= Wide))
        {
            tab.IsWide = availableSize.Width >= Wide;
        }

        return base.MeasureOverride(availableSize);
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _finger.Watch(TopLevel.GetTopLevel(this));
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _finger.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    // why: the page must not move under a finger that is tapping a button, see Finger
    private void Typing()
    {
        if (DataContext is SessionTab tab)
        {
            var box = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as TextBox;
            var typing = box is not null && Chat.IsVisualAncestorOf(box);
            tab.IsTypingThere = box is not null && Terminal.IsVisualAncestorOf(box);
            tab.IsTyping = typing || (tab.IsTyping && _finger.IsDown);
        }
    }
}
