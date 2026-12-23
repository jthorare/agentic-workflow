using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.LiveWall;

/// <summary>The Live Wall tab. A sideways drag across the pane steps to the next or the previous session.</summary>
internal sealed partial class PhoneWallView : UserControl
{
    private const double SwipeDistance = 60;

    private Point? _from;

    public PhoneWallView()
    {
        InitializeComponent();
        WallPane.AddHandler(PointerPressedEvent, (_, e) => _from = e.GetPosition(this), RoutingStrategies.Tunnel, handledEventsToo: true);
        WallPane.AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        SizeChanged += (_, _) => Measured();
        DataContextChanged += (_, _) => Measured();
    }

    public static IValueConverter IsOk { get; } = new FuncValueConverter<object, bool>(static tone => tone is PhoneTone.Ok);

    public static IValueConverter IsWarning { get; } = new FuncValueConverter<object, bool>(static tone => tone is PhoneTone.Warning);

    private void Measured()
    {
        if (Bounds.Width > 0 && DataContext is PhoneWallViewModel wall)
        {
            wall.SetWidth(Bounds.Width);
        }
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
        if (Math.Abs(moved.X) >= SwipeDistance && Math.Abs(moved.X) > 2 * Math.Abs(moved.Y))
        {
            wall.Step(moved.X < 0 ? 1 : -1);
        }
    }
}
