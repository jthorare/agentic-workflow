using System.ComponentModel;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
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

    public MarkLayer()
    {
        InitializeComponent();
        AutomationProperties.SetName(this, Labels.FaultLayerName);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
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

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        e.Handled = true;
        if (_marking is { HasPart: false } marking && At(e) is var (across, down))
        {
            _ = marking.Hover(across, down, CancellationToken.None);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        e.Handled = true;
        if (_marking is { ShowsLarge: true } large)
        {
            large.ToggleLarge();
        }
        else if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && At(e) is var (across, down))
        {
            _ = _marking?.Mark(across, down, CancellationToken.None);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerReleased(e);
        e.Handled = true;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerWheelChanged(e);
        e.Handled = true;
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
        var at = e.GetPosition(this);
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
