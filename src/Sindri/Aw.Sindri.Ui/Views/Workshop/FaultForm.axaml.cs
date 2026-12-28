using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.Views.Workshop;

#pragma warning disable MA0182 // why: the page of the Workshop (issue 7046) puts it beside its web view
/// <summary>The button that starts marking and the form of a marked fault. Enter sends, Shift and Enter makes a line, Esc stops.</summary>
internal sealed partial class FaultForm : UserControl
{
    private FaultMarkViewModel? _marking;

    public FaultForm()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeys, RoutingStrategies.Tunnel);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _marking?.PropertyChanged -= OnMarkingChanged;
        _marking = DataContext as FaultMarkViewModel;
        _marking?.PropertyChanged += OnMarkingChanged;
        DrawPicture();
    }

    private void OnMarkingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(FaultMarkViewModel.HasPart), StringComparison.Ordinal) && _marking is { HasPart: true })
        {
            // why: the box is drawn after this, and nothing hidden takes the focus
            Dispatcher.UIThread.Post(() => FaultSentence.Focus(), DispatcherPriority.Loaded);
        }
        else if (string.Equals(e.PropertyName, nameof(FaultMarkViewModel.HasPicture), StringComparison.Ordinal))
        {
            DrawPicture();
        }
    }

    private void DrawPicture()
    {
        var before = FaultPicture.Source as Bitmap;
        FaultPicture.Source = _marking?.Picture is { } picture ? Read(picture.Png) : null;
        before?.Dispose();
        if (FaultPicture.Source is null && _marking?.Picture is not null)
        {
            _marking.DropPicture();
        }
    }

    private static Bitmap? Read(ReadOnlyMemory<byte> png)
    {
        using var file = new MemoryStream(png.ToArray());
        try
        {
            return new Bitmap(file);
        }
        catch (ArgumentException)
        {
            return null;   // why: a file that is no picture is not drawn, and then it is not sent
        }
    }

    private void OnKeys(object? sender, KeyEventArgs e)
    {
        if (_marking is not { IsMarking: true } marking || FaultBoards.IsDropDownOpen || FaultTargets.IsDropDownOpen)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            marking.Stop();
        }
        else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && ReferenceEquals(e.Source, FaultSentence))
        {
            e.Handled = true;
            _ = marking.Send(start: true, CancellationToken.None);
        }
    }

    private void OnMark(object? sender, RoutedEventArgs e) => _ = _marking?.Start(CancellationToken.None);

    private void OnStop(object? sender, RoutedEventArgs e) => _marking?.Stop();

    private void OnPicture(object? sender, RoutedEventArgs e) => _marking?.TogglePicture();

    private void OnSend(object? sender, RoutedEventArgs e) => _ = _marking?.Send(start: true, CancellationToken.None);

    private void OnAddOnly(object? sender, RoutedEventArgs e) => _ = _marking?.Send(start: false, CancellationToken.None);

    private void OnOpenCard(object? sender, RoutedEventArgs e) => _marking?.OpenSentCard();
}
#pragma warning restore MA0182
