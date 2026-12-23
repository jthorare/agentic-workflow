using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The Needs You tab. It says when a person touches the cards or types in one, so that none moves meanwhile.</summary>
internal sealed partial class NeedsYouView : UserControl
{
    /// <summary>Gets what lays out one question's answers.</summary>
    public static FuncTemplate<Panel?> Answers { get; } = new(static () => new AnswerRow());

    /// <summary>Gets what tells whether a typed answer says anything.</summary>
    public static IValueConverter SaysSomething { get; } = new FuncValueConverter<string?, bool>(static text => !string.IsNullOrWhiteSpace(text));

    public NeedsYouView()
    {
        InitializeComponent();
        PickList.Follow(this, Stacked, Side, Beside, () => Tab?.Panes);
        // why: opening or closing the phone takes the box being typed in off the screen, and it can't tell that itself any more
        SizeChanged += (_, _) => Later(static _ => { });
        AddHandler(PointerPressedEvent, (_, e) => Landed(e.Pointer.Id), RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, (_, e) => Later(hands => hands.Up(e.Pointer.Id)), RoutingStrategies.Tunnel, handledEventsToo: true);
        // why: a touch the system takes away, or that turns into a scroll, ends without a release
        AddHandler(PointerCaptureLostEvent, (_, e) => Later(hands => hands.Up(e.Pointer.Id)), handledEventsToo: true);
        AddHandler(ScrollGestureEvent, (_, _) => Now(static hands => hands.Scrolls = true), RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(ScrollGestureEndedEvent, (_, _) => Later(static hands => hands.Scrolls = false), RoutingStrategies.Bubble, handledEventsToo: true);
        // why: a finger gives the focus as it lifts, before the tap: letting go right then would move the list and refuse the tap
        AddHandler(GotFocusEvent, (_, _) => Focused(), RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(LostFocusEvent, (_, _) => Later(static _ => { }), RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private NeedsYouViewModel? Tab => DataContext as NeedsYouViewModel;

    private bool IsTyping => TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox { IsKeyboardFocusWithin: true } box && this.IsVisualAncestorOf(box);

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Now(static hands => hands.Left());
    }

    private void Landed(int finger)
    {
        Tab?.Landed(finger);
        Tell();
    }

    private void Focused()
    {
        if (IsTyping)
        {
            Now(static _ => { });
        }
        else
        {
            Later(static _ => { });
        }
    }

    // why: the tap itself comes after the release, and must still find its card where it was
    private void Later(Action<HandsOn> change)
    {
        if (Tab is { } tab)
        {
            change(tab.Hands);
            Dispatcher.UIThread.Post(() =>
            {
                tab.Hands.Tapped();
                Tell();
            });
        }
    }

    private void Now(Action<HandsOn> change)
    {
        if (Tab is { } tab)
        {
            change(tab.Hands);
            Tell();
        }
    }

    private void Tell()
    {
        if (Tab is { } tab)
        {
            tab.Hands.Types = IsTyping;
            tab.Hold(tab.Hands.Any);
        }
    }
}
