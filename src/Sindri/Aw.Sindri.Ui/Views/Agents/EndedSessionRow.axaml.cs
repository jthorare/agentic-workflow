using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Views.Agents;

/// <summary>One ended session: focus arriving passes up to the page as a routed event.</summary>
internal sealed partial class EndedSessionRow : UserControl
{
    /// <summary>Focus arrived on the row or a control in it.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> SelectEvent = RoutedEvent.Register<EndedSessionRow, RoutedEventArgs>(nameof(SelectEvent), RoutingStrategies.Bubble);

    public EndedSessionRow()
    {
        InitializeComponent();
        AddHandler(GotFocusEvent, (_, _) => RaiseEvent(new RoutedEventArgs(SelectEvent, this)));
    }

    /// <summary>The row's key.</summary>
    internal string Key => (DataContext as EndedSessionViewModel)?.Key ?? string.Empty;

    // The button's popup opens by itself; the message is read when it is asked for.
    private void OnMessage(object? sender, RoutedEventArgs e) => ReadMessage();

    // Enter on the row opens the same popup: beside an open terminal the button has no room.
    private void OnFrameKey(object? sender, KeyEventArgs e)
    {
        if (e is not { Key: Avalonia.Input.Key.Enter, KeyModifiers: KeyModifiers.None } || !ReferenceEquals(e.Source, EndedRowFrame))
        {
            return;
        }

        e.Handled = true;
        ReadMessage();
        EndedMessage.Flyout?.ShowAt(EndedMessage.IsEffectivelyVisible ? EndedMessage : EndedRowFrame);
    }

    private void ReadMessage() => _ = (DataContext as EndedSessionViewModel)?.LastMessage?.Load(CancellationToken.None);

    private void OnCopy(object? sender, RoutedEventArgs e) => _ = (DataContext as EndedSessionViewModel)?.Copy(CancellationToken.None);
}
