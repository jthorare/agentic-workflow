#pragma warning disable MA0182 // the terminal view hosts the pane; a drawer and the wall follow (boards spec PR 8, PR 12)
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.Views.Layout;

namespace Aw.Sindri.Ui.Views.Terminal;

/// <summary>
/// The live pane with no chrome (boards spec PR 4, F5): the framed <see cref="Controls.TerminalPaneControl"/>, the card states, the ended banner and the read-only strip of
/// a <see cref="TerminalViewViewModel"/>. It owns no socket and routes no key: the host draws frames into <see cref="PaneDrawing"/>, sends keys, and keeps the focus escape
/// (the view model's Route: F6, Shift+F6 and the second chord). It reports <see cref="AttentionChanged"/>, which sets how often Serve captures the pane: with the keys in
/// the active window, on screen, or off screen (hidden, scrolled away, or in a minimized window).
/// </summary>
internal sealed partial class EmbeddedTerminalPane : UserControl
{
    private const double LinesPerWheelNotch = 3.0;

    private TerminalViewViewModel? _followed;
    private bool _attached;
    private Rect? _viewport;   // none until the first layout says where the scrollers around the pane have put it
    private Window? _window;
    private bool _windowActive = true;   // until the window says otherwise: a pane in a host with no window (a test, a popup) keeps its keys
    private bool _minimized;
    private double _wheelRemainder;

    public EmbeddedTerminalPane()
    {
        InitializeComponent();
        DragDrop.SetAllowDrop(this, value: true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, (_, e) => _ = Drop(e));
        Pane.FitChanged += (_, e) => FitChanged?.Invoke(this, e);
        PaneFrame.AddHandler(PointerPressedEvent, OnPanePressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        PaneFrame.AddHandler(PointerWheelChangedEvent, OnPaneWheelChanged, RoutingStrategies.Tunnel);
        DataContextChanged += (_, _) => Follow();
        EffectiveViewportChanged += OnViewportChanged;
        LayoutUpdated += (_, _) => Attend();   // an ancestor that hides or shows the pane makes a layout pass: that is when IsEffectivelyVisible is read again
        OpenInRexButton.Content = Labels.TerminalOpenInRex;
    }

    // why: the line stays: the person may answer first and paste after
    private void OnCopyHeld(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TerminalViewViewModel { HasHeldLine: true } view && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            _ = clipboard.SetTextAsync(view.HeldPaths);
        }
    }

    private void OnForgetHeld(object? sender, RoutedEventArgs e) => (DataContext as TerminalViewViewModel)?.ForgetHeld();

    /// <summary>Raised when the drawing area changes the columns and rows it fits.</summary>
    internal event EventHandler<TerminalSizeEventArgs>? FitChanged;

    /// <summary>Raised when the pane gets or loses the keys, shows, hides or scrolls off screen: the host sends it to the socket as an `attention` message.</summary>
    internal event EventHandler<TerminalAttentionEventArgs>? AttentionChanged;

    /// <summary>Raised on mouse wheel or trackpad vertical scroll over the live pane: the host forwards it to the socket.</summary>
    internal event EventHandler<TerminalWheelEventArgs>? WheelScrolled;

    /// <summary>The pane the socket's frames are drawn into.</summary>
    internal ITerminalPane PaneDrawing => Pane;

    /// <summary>The attention the pane has now; <see cref="TerminalAttention.Hidden"/> until it is on screen.</summary>
    internal TerminalAttention Attention { get; private set; } = TerminalAttention.Hidden;

    /// <summary>
    /// The attention for one state of the pane. Hidden wins: a pane that is not shown, or scrolled out of its viewport, is never captured, even when its view model still
    /// says it has the keys.
    /// </summary>
    /// <param name="shown">True when the pane is in a window and no ancestor hides it.</param>
    /// <param name="inViewport">True when some of the pane is inside the viewport of the scrollers around it.</param>
    /// <param name="hasKeys">True when the pane has the keys.</param>
    /// <returns>The attention.</returns>
    internal static TerminalAttention AttentionOf(bool shown, bool inViewport, bool hasKeys) =>
        !shown || !inViewport ? TerminalAttention.Hidden : hasKeys ? TerminalAttention.Focused : TerminalAttention.Visible;

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        _window = TopLevel.GetTopLevel(this) as Window;
        if (_window is { } window)
        {
            window.Activated += OnWindowActivated;
            window.Deactivated += OnWindowDeactivated;
            window.PropertyChanged += OnWindowPropertyChanged;
            _windowActive = window.IsActive;
            _minimized = window.WindowState == WindowState.Minimized;
        }
        else
        {
            var away = GetValue(AppFront.AwayProperty);
            (_windowActive, _minimized) = (!away, away);
        }

        Attend();
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        if (_window is { } window)
        {
            window.Activated -= OnWindowActivated;
            window.Deactivated -= OnWindowDeactivated;
            window.PropertyChanged -= OnWindowPropertyChanged;
            (_window, _windowActive, _minimized) = (null, true, false);
        }

        Attend();
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        // A phone's app in the background: the pane is off screen, as in a minimised window.
        if (change.Property == AppFront.AwayProperty && _window is null)
        {
            var away = change.GetNewValue<bool>();
            WindowChanged(active: !away, minimized: away);
        }
    }

    /// <summary>
    /// The window around the pane got or lost the desktop's focus, or was minimized or restored. A pane in a window that is not the active one has no keys (5 captures a
    /// second, not 15), and a pane in a minimized window is off screen (none), whatever its view model says.
    /// </summary>
    /// <param name="active">True when the window is the active one.</param>
    /// <param name="minimized">True when the window is minimized.</param>
    internal void WindowChanged(bool active, bool minimized)
    {
        (_windowActive, _minimized) = (active, minimized);
        Attend();
    }

    private void OnWindowActivated(object? sender, EventArgs e) => WindowChanged(active: true, _minimized);

    private void OnWindowDeactivated(object? sender, EventArgs e) => WindowChanged(active: false, _minimized);

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty && sender is Window window)
        {
            WindowChanged(_windowActive, window.WindowState == WindowState.Minimized);
        }
    }

    // A press in the pane (or on its card) gives it the keys; the host then moves keyboard focus here.
    private void OnPanePressed(object? sender, PointerPressedEventArgs e) => (DataContext as TerminalViewViewModel)?.ClickPane();

    private void OnPaneWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (WheelScrolled is not { } handler || _followed is { HasCard: true })
        {
            return;
        }

        var deltaY = e.Delta.Y;
        if (deltaY == 0)
        {
            return;   // leave pure horizontal swipes to outer scrollers (board / wall columns)
        }

        e.Handled = true;
        var lines = AccumulateWheelLines(deltaY);
        if (lines == 0)
        {
            return;
        }

        var (col, row) = CellAt(e.GetPosition(Pane));
        handler.Invoke(this, new TerminalWheelEventArgs(lines, col, row));
    }

    private int AccumulateWheelLines(double deltaY)
    {
        if ((_wheelRemainder > 0 && deltaY < 0) || (_wheelRemainder < 0 && deltaY > 0))
        {
            _wheelRemainder = 0;   // direction reversed: drop leftover sub-line fraction immediately
        }

        _wheelRemainder += deltaY * LinesPerWheelNotch;
        var lines = (int)Math.Truncate(_wheelRemainder);
        _wheelRemainder -= lines;
        return lines;
    }

    private (int Col, int Row) CellAt(Point position)
    {
        var cell = Pane.CellSize;
        if (cell.Width <= 0 || cell.Height <= 0)
        {
            return (0, 0);
        }

        var col = Math.Max(1, (int)(position.X / cell.Width) + 1);
        var row = Math.Max(1, (int)(position.Y / cell.Height) + 1);
        return (col, row);
    }

    private void OnCardButton(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: TerminalCardButtonItem item } && DataContext is TerminalViewViewModel vm)
        {
            vm.Press(item.Button);
        }
    }

    private void OnOpenInRex(object? sender, RoutedEventArgs e) => (DataContext as TerminalViewViewModel)?.OpenInRex();

    // The viewport is in the pane's coordinates and is not cut to the pane: a pane that is scrolled away (a wall column) gets one that lies outside its bounds.
    private bool InViewport => _viewport is not { } viewport || viewport.Intersects(new Rect(Bounds.Size));

    private void OnViewportChanged(object? sender, EffectiveViewportChangedEventArgs e)
    {
        _viewport = e.EffectiveViewport;
        Attend();
    }

    private void Follow()
    {
        _wheelRemainder = 0;
        _followed?.PropertyChanged -= OnViewModelChanged;
        _followed = DataContext as TerminalViewViewModel;
        _followed?.PropertyChanged += OnViewModelChanged;
        Attend();
    }

    // The view model raises every property on each refresh (each frame), so only a real change of attention is reported.
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(TerminalViewViewModel.IsPaneAccented), StringComparison.Ordinal))
        {
            Attend();
        }
    }

    private void Attend()
    {
        var now = AttentionOf(_attached && IsEffectivelyVisible && !_minimized, InViewport, _windowActive && _followed?.IsPaneAccented == true);
        if (now == Attention)
        {
            return;
        }

        Attention = now;
        AttentionChanged?.Invoke(this, new TerminalAttentionEventArgs(now));
    }

    // A file or a picture can be dropped on the pane; dropped text is not typed.
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = DataContext is TerminalViewViewModel { IsReadOnly: false, Uploads: not null } && (e.DataTransfer.Contains(DataFormat.File) || e.DataTransfer.Contains(DataFormat.Bitmap))
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private async Task Drop(DragEventArgs e)
    {
        e.Handled = true;
        if (DataContext is not TerminalViewViewModel view)
        {
            return;
        }

        try
        {
            var files = await TerminalFiles.Dropped(e.DataTransfer).ConfigureAwait(true);
            await view.Attach(files, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ObjectDisposedException or OperationCanceledException or NotSupportedException or ArgumentException)
        {
            // the dropped thing couldn't be read: nothing is sent
        }
    }
}
