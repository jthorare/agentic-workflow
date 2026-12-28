using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Connections;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Views.Connections;

/// <summary>One connection: a click on the row outside its buttons is passed up to the page as a routed event.</summary>
internal sealed partial class ConnectionRow : UserControl
{
    /// <summary>A row or title click: open the connection's sheet.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> OpenEvent = RoutedEvent.Register<ConnectionRow, RoutedEventArgs>(nameof(OpenEvent), RoutingStrategies.Bubble);

    public ConnectionRow()
    {
        InitializeComponent();
        AddHandler(PointerReleasedEvent, OnPointerReleased);
    }

    /// <summary>The row's connection.</summary>
    internal ConnectionRowViewModel? Connection => DataContext as ConnectionRowViewModel;

    private void OnOpen(object? sender, RoutedEventArgs e) => RaiseEvent(new RoutedEventArgs(OpenEvent, this));

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!RowRelease.Opens(this, e, ConnectionRowActions))
        {
            return;
        }

        RaiseEvent(new RoutedEventArgs(OpenEvent, this));
        e.Handled = true;
    }
}
