using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.Views.Workshop;

#pragma warning disable MA0182 // why: ShellView.axaml places it in a Deferred template, which the analyzer cannot see
/// <summary>The Workshop: Enter in the address opens it, and with nothing open yet the address has the focus.</summary>
internal sealed partial class WorkshopPage : UserControl
{
    private WorkshopPageViewModel? _followed;
    private Window? _window;

    public WorkshopPage()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnPageKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnPageKeyUp, RoutingStrategies.Tunnel);
        LostFocus += OnPageLostFocus;
    }

    private WorkshopPageViewModel? Page => DataContext as WorkshopPageViewModel;

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_followed is { } previous)
        {
            previous.Shown -= OnShown;
            previous.Marking?.Stopped -= OnMarkingStopped;
            previous.Xray?.PropertyChanged -= OnXrayChanged;
        }

        _followed = Page;
        if (_followed is { } current)
        {
            current.Shown += OnShown;
            current.Marking?.Stopped += OnMarkingStopped;
            current.Xray?.PropertyChanged += OnXrayChanged;
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is Window window)
        {
            _window = window;
            _window.Deactivated += OnWindowDeactivated;
        }

        OnShown(this, EventArgs.Empty);   // built because it shows: the view model said so before there was a view
    }

    // Once it is laid out: before that it can't take the focus.
    private void OnShown(object? sender, EventArgs e) => Dispatcher.UIThread.Post(FocusAddress, DispatcherPriority.Loaded);

    private void FocusAddress()
    {
        if (Page is { IsEmpty: true } && IsEffectivelyVisible)
        {
            _ = WorkshopAddress.Focus(NavigationMethod.Tab);
        }
    }

    // The form and the layer are gone, and the keyboard was in one of them.
    private void OnMarkingStopped(object? sender, EventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        if (WorkshopMark is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true })
        {
            _ = WorkshopMark.Focus();
        }
    }, DispatcherPriority.Loaded);

    // When X-Ray closes while focus was inside its panel, return focus to the toolbar toggle.
    private void OnXrayChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(WorkshopXrayViewModel.IsOpen), StringComparison.Ordinal)
            && Page?.Xray is { IsOpen: false })
        {
            Dispatcher.UIThread.Post(RestoreXrayFocusIfLost, DispatcherPriority.Loaded);
        }
    }

    private void RestoreXrayFocusIfLost()
    {
        if (IsEffectivelyVisible
            && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is null
            && WorkshopXray is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true })
        {
            _ = WorkshopXray.Focus();
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _window?.Deactivated -= OnWindowDeactivated;
        _window = null;
        Page?.SetXrayHeld(held: false);
    }

    private void OnWindowDeactivated(object? sender, EventArgs e) => Page?.SetXrayHeld(held: false);

    private void OnPageLostFocus(object? sender, RoutedEventArgs e)
    {
        if (!IsKeyboardFocusWithin)
        {
            Page?.SetXrayHeld(held: false);
        }
    }

    private void OnPageKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.LeftAlt or Key.RightAlt)
        {
            Page?.SetXrayHeld(held: true);
        }
        else if (e.Key == Key.Escape && Page?.Xray is { IsOpen: true } xray)
        {
            xray.Close();
        }
    }

    private void OnPageKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.LeftAlt or Key.RightAlt)
        {
            Page?.SetXrayHeld(held: false);
        }
    }

    private void OnTwo(object? sender, RoutedEventArgs e) => Page?.ToggleSecond();

    private void OnMark(object? sender, RoutedEventArgs e) => Page?.Mark();

    private void OnXray(object? sender, RoutedEventArgs e) => Page?.ToggleXray();

    private void OnAddressKey(object? sender, KeyEventArgs e)
    {
        if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None })
        {
            e.Handled = true;
            Page?.Open();
        }
    }

    private void OnOpen(object? sender, RoutedEventArgs e) => Page?.Open();

    private void OnBack(object? sender, RoutedEventArgs e) => Page?.Back();

    private void OnForward(object? sender, RoutedEventArgs e) => Page?.Forward();

    private void OnReload(object? sender, RoutedEventArgs e) => Page?.Reload();
}
#pragma warning restore MA0182
