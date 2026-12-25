using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Tour;

namespace Aw.Sindri.Ui.Views.Tour;

/// <summary>The five-step first-run tour overlay view (#6111): arrows, digits 1–5, and buttons step through the tour; scrim click skips.</summary>
internal sealed partial class FirstTourOverlay : UserControl
{
    public FirstTourOverlay()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Bubble);
    }

    private FirstTourViewModel? Tour => DataContext as FirstTourViewModel;

    internal void FocusTour() => _ = TourNextButton.Focus(NavigationMethod.Tab);

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (Tour is not { IsOpen: true } tour || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        if (StepDigit(e.Key) is { } step)
        {
            tour.GoToStep(step);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Right || (e.Key == Key.Enter && e.Source is not Button))
        {
            tour.Next();
            e.Handled = true;
        }
        else if (e.Key == Key.Left)
        {
            tour.Back();
            e.Handled = true;
        }
    }

    private static int? StepDigit(Key key) =>
        key is >= Key.D1 and <= Key.D5 ? key - Key.D1 + 1
        : key is >= Key.NumPad1 and <= Key.NumPad5 ? key - Key.NumPad1 + 1
        : null;

    private void OnNext(object? sender, RoutedEventArgs e) => Tour?.Next();
    private void OnBack(object? sender, RoutedEventArgs e) => Tour?.Back();
    private void OnSkip(object? sender, RoutedEventArgs e) => Tour?.Close();
    private void OnScrim(object? sender, PointerPressedEventArgs e) => Tour?.Close();

    private void OnDotClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: TourStepDot dot })
        {
            Tour?.GoToStep(dot.Number);
        }
    }
}
