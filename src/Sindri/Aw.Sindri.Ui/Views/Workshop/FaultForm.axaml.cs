using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.Views.Workshop;

#pragma warning disable MA0182 // why: WorkshopPage.axaml places it, which the analyzer cannot see
/// <summary>The form of a marked fault, beside the page. Enter sends, Shift and Enter makes a line, Esc closes the large picture, then stops.</summary>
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
        if (!PictureFile.Draw(FaultPicture, _marking?.Picture))
        {
            _marking?.DropPicture();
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
            marking.Leave();
        }
        else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && ReferenceEquals(e.Source, FaultSentence))
        {
            e.Handled = true;
            _ = marking.Send(start: true, CancellationToken.None);
        }
    }

    private void OnStop(object? sender, RoutedEventArgs e) => _marking?.Stop();

    private void OnUndo(object? sender, RoutedEventArgs e) => _marking?.UndoText();

    private void OnLarge(object? sender, RoutedEventArgs e) => _marking?.ToggleLarge();

    private void OnDismiss(object? sender, RoutedEventArgs e) => _marking?.Dismiss();

    private void OnPicture(object? sender, RoutedEventArgs e) => _marking?.TogglePicture();

    private void OnSend(object? sender, RoutedEventArgs e) => _ = _marking?.Send(start: true, CancellationToken.None);

    private void OnAddOnly(object? sender, RoutedEventArgs e) => _ = _marking?.Send(start: false, CancellationToken.None);

    private void OnOpenCard(object? sender, RoutedEventArgs e) => _marking?.OpenSentCard();
}
#pragma warning restore MA0182
