using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>A modal over a mounted page. Its editor stays mounted when the link drops.</summary>
internal sealed partial class ModalSheetHost : UserControl
{
    private Control? _trigger;
    private Func<bool>? _canDismiss;
    private Func<Control?>? _fallback;

    public ModalSheetHost()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
    }

    internal void Present(Control trigger, string title, Control content, Func<bool>? canDismiss = null, Func<Control?>? fallback = null)
    {
        _trigger = trigger;
        _fallback = fallback;
        _canDismiss = canDismiss;
        Heading.Text = title;
        Body.Content = content;

        // why: such a page scrolls by itself and keeps its main button above the keyboard
        Scroll.VerticalScrollBarVisibility = content.Classes.Contains("fills") ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Hidden;
        IsVisible = true;
        Dispatcher.UIThread.Post(() =>
        {
            if (IsVisible)
            {
                _ = Heading.Focus();
            }
        }, DispatcherPriority.Loaded);
    }

    internal void Dismiss()
    {
        if (_canDismiss?.Invoke() == false)
        {
            return;
        }

        IsVisible = false;
        Body.Content = null;
        if ((_trigger is not { IsEffectivelyVisible: true } || !_trigger.Focus()) && _fallback is { } fallback)
        {
            Dispatcher.UIThread.Post(() => _ = fallback()?.Focus(), DispatcherPriority.Loaded);
        }

        (_trigger, _canDismiss, _fallback) = (null, null, null);
    }

    private void Cancel(object? sender, RoutedEventArgs e) => Dismiss();

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Dismiss();
        }
    }
}
