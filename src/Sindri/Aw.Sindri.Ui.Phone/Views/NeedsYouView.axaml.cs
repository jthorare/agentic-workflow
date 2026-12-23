using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The Needs You tab. It says when a person touches the cards or types in one, so that none moves meanwhile.</summary>
internal sealed partial class NeedsYouView : UserControl
{
    private bool _touching;

    /// <summary>Gets what lays out one question's answers.</summary>
    public static FuncTemplate<Panel?> Answers { get; } = new(static () => new AnswerRow());

    /// <summary>Gets what tells whether a typed answer says anything.</summary>
    public static IValueConverter SaysSomething { get; } = new FuncValueConverter<string?, bool>(static text => !string.IsNullOrWhiteSpace(text));

    public NeedsYouView()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, (_, _) => Touch(on: true), RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, (_, _) => Touch(on: false), RoutingStrategies.Tunnel, handledEventsToo: true);
        // why: once a touch scrolls, its end comes as this event and not as a release
        AddHandler(ScrollGestureEndedEvent, (_, _) => Touch(on: false), RoutingStrategies.Bubble, handledEventsToo: true);
        // why: a finger gives the focus as it lifts, before the tap: letting go right then would move the list and refuse the tap
        AddHandler(GotFocusEvent, (_, _) => Focused(), RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(LostFocusEvent, (_, _) => Later(), RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _touching = false;
        (DataContext as NeedsYouViewModel)?.Hold(on: false);
    }

    private void Touch(bool on)
    {
        _touching = on;
        if (on)
        {
            Tell();
        }
        else
        {
            Later();
        }
    }

    // why: the tap itself comes after the release, and must still find its card where it was
    private void Later() => Dispatcher.UIThread.Post(Tell);

    private void Focused()
    {
        if (IsInUse)
        {
            Tell();
        }
        else
        {
            Later();
        }
    }

    private bool IsInUse => _touching || (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox { IsKeyboardFocusWithin: true } box && this.IsVisualAncestorOf(box));

    private void Tell() => (DataContext as NeedsYouViewModel)?.Hold(IsInUse);
}
