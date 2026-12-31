using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.Views.Workshop;

#pragma warning disable MA0182 // why: WorkshopPage.axaml lays it over the web view, which the analyzer cannot see
/// <summary>
/// The layer over the running page while a person marks a fault: it takes the pointer, Tab, Enter and Esc, asks for the part under a point, and draws the outline or the large picture.
/// Put it in the same cell as the page's view, after it. The page needs no change and gets no event.
/// </summary>
internal sealed partial class MarkLayer : UserControl
{
    private FaultMarkViewModel? _marking;
    private Window? _overlay;

    public MarkLayer()
    {
        InitializeComponent();
        AutomationProperties.SetName(this, Labels.FaultLayerName);
        MarkSurface.PointerMoved += MoveOverPage;
        MarkSurface.PointerPressed += PressPage;
        MarkSurface.PointerReleased += static (_, e) => e.Handled = true;
        MarkSurface.PointerWheelChanged += static (_, e) => e.Handled = true;
        LayoutUpdated += PlaceSurface;
        DetachedFromVisualTree += (_, _) => CloseOverlay();
    }

    // A WKWebView is a native child above the window's drawing surface. Move the whole
    // pointer target with the outline and preview, leaving keyboard focus in the window.
    private void PlaceSurface(object? sender, EventArgs e)
    {
        if (!IsEffectivelyVisible || Bounds.Width <= 0 || Bounds.Height <= 0 || TopLevel.GetTopLevel(this) is not Window owner ||
            Parent is not Panel panel || !panel.Children.Any(static child => child is WebSurface { Page.RequiresNativeOverlay: true }))
        {
            CloseOverlay();
            return;
        }

        if (_overlay is null)
        {
            MarkHost.Child = null;
            _overlay = new Window
            {
                WindowDecorations = WindowDecorations.None,
                ShowInTaskbar = false,
                ShowActivated = false,
                CanResize = false,
                Background = Brushes.Transparent,
                TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
                Content = new Decorator { Child = MarkSurface },
                DataContext = _marking,
                Position = this.PointToScreen(default),
                Width = Bounds.Width,
                Height = Bounds.Height,
            };
            owner.PositionChanged += MoveOverlay;
            _overlay.Show(owner);
            return;
        }

        _overlay.Width = Bounds.Width;
        _overlay.Height = Bounds.Height;
        MoveOverlay(this, EventArgs.Empty);
    }

    private void MoveOverlay(object? sender, EventArgs e)
    {
        if (_overlay is { } overlay && this.PointToScreen(default) is var position && overlay.Position != position)
        {
            overlay.Position = position;
        }
    }

    private void CloseOverlay()
    {
        if (_overlay is not { } overlay)
        {
            return;
        }

        _overlay = null;
        if (overlay.Owner is Window owner)
        {
            owner.PositionChanged -= MoveOverlay;
        }

        if (overlay.Content is Decorator host)
        {
            host.Child = null;
        }

        overlay.Close();
        MarkHost.Child = MarkSurface;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        CloseOverlay();
        _marking?.PropertyChanged -= OnMarkingChanged;
        _marking = DataContext as FaultMarkViewModel;
        _marking?.PropertyChanged += OnMarkingChanged;
        Draw();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Draw();
    }

    private void MoveOverPage(object? sender, PointerEventArgs e)
    {
        e.Handled = true;
        if (_marking is { HasPart: false } marking && At(e) is var (across, down))
        {
            _ = marking.Hover(across, down, CancellationToken.None);
        }
    }

    private void PressPage(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        _overlay?.Owner?.Activate();
        if (_marking is { ShowsLarge: true } large)
        {
            large.ToggleLarge();
        }
        else if (e.GetCurrentPoint(MarkSurface).Properties.IsLeftButtonPressed && At(e) is var (across, down))
        {
            _ = _marking?.Mark(across, down, CancellationToken.None);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && _marking is { IsMarking: true } marking)
        {
            e.Handled = true;
            marking.Leave();
        }
        else if (_marking is { IsMarking: true, HasPart: false, ShowsLarge: false } at && e.Key == Key.Tab && (e.KeyModifiers & ~KeyModifiers.Shift) == KeyModifiers.None)
        {
            e.Handled = true;
            _ = at.Step(back: e.KeyModifiers == KeyModifiers.Shift, CancellationToken.None);
        }
        else if (_marking is { IsMarking: true, HasNear: true } near && e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None })
        {
            e.Handled = true;
            _ = near.Take(CancellationToken.None);
        }
    }

    private (double Across, double Down)? At(PointerEventArgs e)
    {
        var at = e.GetPosition(MarkSurface);
        return Bounds is { Width: > 0, Height: > 0 } && at.X >= 0 && at.Y >= 0 && at.X < Bounds.Width && at.Y < Bounds.Height ? (at.X / Bounds.Width, at.Y / Bounds.Height) : null;
    }

    private void OnMarkingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(FaultMarkViewModel.Outline), StringComparison.Ordinal))
        {
            Draw();
        }
        else if (string.Equals(e.PropertyName, nameof(FaultMarkViewModel.ShowsLarge), StringComparison.Ordinal))
        {
            _ = PictureFile.Draw(MarkPicture, _marking is { ShowsLarge: true } marking ? marking.Picture : null);
        }
        else if (string.Equals(e.PropertyName, nameof(FaultMarkViewModel.IsMarking), StringComparison.Ordinal) && _marking is { IsMarking: true })
        {
            // why: the layer is drawn after this, and nothing hidden takes the focus; Esc needs it here
            Dispatcher.UIThread.Post(() => Focus(), DispatcherPriority.Loaded);
        }
    }

    private void Draw()
    {
        MarkOutline.IsVisible = _marking?.Outline is not null;
        if (_marking?.Outline is not { } box)
        {
            return;
        }

        Canvas.SetLeft(MarkOutline, box.Left * Bounds.Width);
        Canvas.SetTop(MarkOutline, box.Top * Bounds.Height);
        MarkOutline.Width = box.Width * Bounds.Width;
        MarkOutline.Height = box.Height * Bounds.Height;
    }
}
#pragma warning restore MA0182
