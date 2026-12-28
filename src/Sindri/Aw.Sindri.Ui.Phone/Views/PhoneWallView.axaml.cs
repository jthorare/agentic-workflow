using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The Live Wall tab. A sideways drag across the pane steps to the next or the previous session.</summary>
internal sealed partial class PhoneWallView : UserControl
{
    private const double SwipeDistance = 60;

    private Point? _from;
    private bool _moreLeft;
    private bool _moreRight;
    private HomeView? _home;

    public PhoneWallView()
    {
        InitializeComponent();
        WallPane.AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        WallPane.AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        SizeChanged += (_, _) => Measured();
        DataContextChanged += (_, _) => Measured();
        DataContextChanged += (_, _) => Hear(DataContext as PhoneWallViewModel);
        WallPane.AddHandler(GotFocusEvent, OnKeyboard);
    }

    public static IValueConverter IsOk { get; } = new FuncValueConverter<object, bool>(static tone => tone is PhoneTone.Ok);

    public static IValueConverter IsWarning { get; } = new FuncValueConverter<object, bool>(static tone => tone is PhoneTone.Warning);

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _home = this.FindAncestorOfType<HomeView>();
        _home?.SizeChanged += OnHomeSized;
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _home?.SizeChanged -= OnHomeSized;
        base.OnDetachedFromVisualTree(e);
    }

    // why: a hidden tab is not measured, so a fold made on another tab is heard from the home screen. Else the wall comes back with the old
    // count of panes and dials a second terminal only to close it.
    private void OnHomeSized(object? sender, SizeChangedEventArgs e)
    {
        if (!IsEffectivelyVisible && DataContext is PhoneWallViewModel wall && e.NewSize.Width > 0)
        {
            wall.SetWidth(e.NewSize.Width);
        }
    }

    private void Measured()
    {
        if (Bounds.Width > 0 && DataContext is PhoneWallViewModel wall)
        {
            wall.SetWidth(Bounds.Width);
        }
    }

    // why: a terminal is wider than the phone and pans sideways; a drag only changes the session when the text could not move that way
    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        var pan = (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<ScrollViewer>().FirstOrDefault();
        _from = e.GetPosition(this);
        _moreRight = pan is not null && pan.Offset.X < pan.Extent.Width - pan.Viewport.Width - 1;
        _moreLeft = pan is not null && pan.Offset.X > 1;
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_from is not { } from || DataContext is not PhoneWallViewModel wall)
        {
            return;
        }

        _from = null;
        var moved = e.GetPosition(this) - from;
        // why: a drag that goes mostly up or down is a scroll of the screen, not a swipe
        var panned = moved.X < 0 ? _moreRight : _moreLeft;
        if (!panned && Math.Abs(moved.X) >= SwipeDistance && Math.Abs(moved.X) > 2 * Math.Abs(moved.Y))
        {
            wall.Step(moved.X < 0 ? 1 : -1);
        }
    }
}
