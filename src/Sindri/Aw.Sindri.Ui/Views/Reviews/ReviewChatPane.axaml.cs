#pragma warning disable MA0182 // ShellWindow hosts the pane in a compiled DataTemplate
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Views.Reviews;

/// <summary>The review chat pane (#5525 R3): its drag edge, Start, the live terminal, the ask panel and the input. It draws the socket's frames and forwards the pane's size and attention; the view model owns the socket.</summary>
internal sealed partial class ReviewChatPane : UserControl
{
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private ReviewChatViewModel? _wired;

    public ReviewChatPane()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Rewire();
        DetachedFromVisualTree += (_, _) => Unwire();
        AttachedToVisualTree += (_, _) => Rewire();
        ReviewChatTerminal.FitChanged += (_, e) => _ = Chat?.Fit(e.Columns, e.Rows);
        ReviewChatTerminal.AttentionChanged += (_, e) => _ = Chat?.Attend(e.Attention);
        _tick.Tick += (_, _) => Chat?.Terminal.Tick();
    }

    private ReviewChatViewModel? Chat => DataContext as ReviewChatViewModel;

    private void Rewire()
    {
        Unwire();
        if (Chat is { } chat)
        {
            chat.DrawFrame = grid => ReviewChatTerminal.PaneDrawing.Draw(grid);
            chat.DraftCited += OnCited;
            _wired = chat;
            _tick.Start();
        }
    }

    private void Unwire()
    {
        _tick.Stop();
        if (_wired is { } old)
        {
            old.DrawFrame = null;
            old.DraftCited -= OnCited;
            _wired = null;
        }
    }

    // A citation was added: the caret goes to the end so typing goes on after it.
    private void OnCited(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            ReviewChatInput.CaretIndex = ReviewChatInput.Text?.Length ?? 0;
            _ = ReviewChatInput.Focus();
        }, DispatcherPriority.Loaded);

    // The pane sits on the right: dragging left widens it.
    private void OnDrag(object? sender, VectorEventArgs e)
    {
        if (Chat is { } chat)
        {
            chat.DragWidth(chat.Width - e.Vector.X);
        }
    }

    private void OnDragDone(object? sender, VectorEventArgs e) => Chat?.CommitWidth();

    private void OnResetWidth(object? sender, TappedEventArgs e) => Chat?.ResetWidth();

    private void OnStart(object? sender, RoutedEventArgs e) => _ = Chat?.Start(CancellationToken.None);

    private void OnSend(object? sender, RoutedEventArgs e) => _ = Chat?.Send(CancellationToken.None);

    private void OnToggleAsk(object? sender, RoutedEventArgs e) => _ = Chat?.ToggleAsk(CancellationToken.None);

    private void OnAsk(object? sender, RoutedEventArgs e) => _ = Chat?.Ask(CancellationToken.None);

    private void OnInputKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Chat is { CanSend: true } chat)
        {
            e.Handled = true;
            _ = chat.Send(CancellationToken.None);
        }
    }

    private void OnAskKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Chat is { CanAsk: true } chat)
        {
            e.Handled = true;
            _ = chat.Ask(CancellationToken.None);
        }
    }
}
