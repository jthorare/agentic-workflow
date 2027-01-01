using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Mate;
using Aw.Sindri.Ui.Views.Agents;
using Aw.Sindri.Ui.Views.Terminal;

namespace Aw.Sindri.Ui.Views.Mate;

/// <summary>
/// The Centralized Mate's drawer (<see cref="MateDrawerViewModel"/>): the status card and the live terminal. A timer steps the terminal while the drawer is on screen.
/// The pane owns no socket and routes no key, so the drawer does it: the card holds focus, a key typed in it (but not one on a button) goes to the Mate's session,
/// a paste sends the clipboard, and the pane's fitted size goes to the socket.
/// </summary>
internal sealed partial class MateDrawer : UserControl
{
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly TerminalTyping _typing;
    private MateDrawerViewModel? _wired;

    public MateDrawer()
    {
        InitializeComponent();
        _typing = new TerminalTyping(this, SendTyped);
        _tick.Tick += (_, _) => Vm?.Tick();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        MateTerminal.FitChanged += (_, e) => _ = Vm?.Fit(e.Columns, e.Rows);
        MateTerminal.WheelScrolled += (_, e) => _ = Vm?.ScrollWheel(e.Lines, e.Column, e.Row);
        DataContextChanged += OnDataContextChanged;
        AttachedToVisualTree += (_, _) => _tick.Start();
        DetachedFromVisualTree += (_, _) => _tick.Stop();
    }

    /// <summary>Puts keyboard focus where the drawer's state calls for it: the card (typing reaches the Mate) while the Mate runs, else the Start button, else Close.</summary>
    internal void FocusEntry()
    {
        Control target = Vm?.IsRunning == true ? MateCard : MateStart.IsEffectivelyVisible ? MateStart : MateClose;
        _ = target.Focus();
    }

    /// <summary>True when keyboard focus sits in the drawer, or on a control that is gone.</summary>
    internal bool HoldsFocus(IInputElement? focused) => IsKeyboardFocusWithin || focused is null or Control { IsEffectivelyVisible: false };

    private MateDrawerViewModel? Vm => DataContext as MateDrawerViewModel;

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        _wired?.DrawFrame = null;
        _wired = Vm;
        if (_wired is { } drawer)
        {
            drawer.DrawFrame = grid => MateTerminal.DrawWithColumns(grid, drawer.CanOpenInRex);
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm is { IsRunning: true } && e.Source is not Button && MateCard.IsKeyboardFocusWithin)
        {
            _typing.Take(e, TerminalKeyNames.From(e.Key, e.KeyModifiers));
        }
    }

    private void SendTyped(string name, string? symbol)
    {
        if (Vm is not { IsRunning: true } vm)
        {
            return;
        }

        if (string.Equals(name, "Shift+PageUp", StringComparison.Ordinal))
        {
            _ = vm.ScrollPage(1);
            return;
        }

        if (string.Equals(name, "Shift+PageDown", StringComparison.Ordinal))
        {
            _ = vm.ScrollPage(-1);
            return;
        }

        _ = TerminalKeyNames.IsPaste(name) ? Paste(vm)
            : TerminalKeyNames.IsPictureKey(name) ? AttachOrKey(vm, name, symbol)
            : vm.SendKey(name, symbol);
    }

    private async Task AttachOrKey(MateDrawerViewModel vm, string name, string? symbol)
    {
        var version = vm.Terminal.TargetVersion;
        if (!await TerminalFiles.TryAttach(vm.Terminal, TopLevel.GetTopLevel(this)?.Clipboard).ConfigureAwait(true) && vm.Terminal.TargetVersion == version)
        {
            _ = await vm.SendKey(name, symbol).ConfigureAwait(true);
        }
    }

    private async Task Paste(MateDrawerViewModel vm)
    {
        if (await TerminalFiles.TryAttach(vm.Terminal, TopLevel.GetTopLevel(this)?.Clipboard).ConfigureAwait(true))
        {
            return;
        }

        string? text;
        try
        {
            text = TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard ? await clipboard.TryGetTextAsync().ConfigureAwait(true) : null;
        }
        catch (Exception ex) when (ex is TimeoutException or System.Runtime.InteropServices.ExternalException or IOException or InvalidOperationException or ObjectDisposedException or OperationCanceledException)
        {
            return;   // clipboard unavailable or locked: drop the paste
        }

        if (!string.IsNullOrEmpty(text))
        {
            _ = await vm.SendPaste(text).ConfigureAwait(true);
        }
    }

    private void OnStart(object? sender, RoutedEventArgs e) => _ = Vm?.Start();

    private void OnOpenInRex(object? sender, RoutedEventArgs e) => _ = Vm?.OpenInRex();

    private void OnClose(object? sender, RoutedEventArgs e) => Vm?.Close();
}
