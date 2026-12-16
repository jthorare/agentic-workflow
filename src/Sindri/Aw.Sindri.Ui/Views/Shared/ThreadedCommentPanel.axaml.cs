using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Views.Shared;

#pragma warning disable MA0182 // why: LinearIssueSheetView.axaml places it, which the analyzer cannot see
/// <summary>
/// An issue's comments as threads: the buttons call their thread's view model, ⌘Enter (Ctrl+Enter elsewhere) in a reply box posts it, and the focus a thread asks for lands on
/// its reply box (just opened) or back on its Reply button (posted or cancelled).
/// </summary>
internal sealed partial class ThreadedCommentPanel : UserControl
{
    private const string ReplyBox = "ThreadReplyBox";
    private const string ReplyButton = "ThreadReplyButton";

    // ⌘ on macOS, Ctrl elsewhere, as the shell window reads it.
    private static readonly KeyModifiers _command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    private ThreadedCommentPanelViewModel? _panel;

    public ThreadedCommentPanel()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnReplyKeyDown, RoutingStrategies.Tunnel);   // the box takes Enter itself, so ⌘Enter is read on the way down
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        _panel?.FocusRequested -= OnFocusRequested;
        _panel = DataContext as ThreadedCommentPanelViewModel;
        _panel?.FocusRequested += OnFocusRequested;

        base.OnDataContextChanged(e);
    }

    private static CommentThreadViewModel? Thread(object? sender) => sender is Control { DataContext: CommentThreadViewModel thread } ? thread : null;

    private void OnReplyKeyDown(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && e.Key == Key.Enter && e.KeyModifiers == _command
            && e.Source is Visual source && source.FindAncestorOfType<TextBox>(includeSelf: true) is { } box && string.Equals(box.Name, ReplyBox, StringComparison.Ordinal)
            && Thread(box) is { CanPost: true } thread)
        {
            e.Handled = true;
            _ = thread.Post(CancellationToken.None);
        }
    }

    private void OnFocusRequested(object? sender, CommentThreadFocusEventArgs e) =>
        Dispatcher.UIThread.Post(() => Focus(e.Thread, e.Where), DispatcherPriority.Loaded);

    // The thread's own box or button: the one named so whose data context is the thread.
    private void Focus(CommentThreadViewModel thread, CommentThreadFocus where)
    {
        var name = where == CommentThreadFocus.ReplyBox ? ReplyBox : ReplyButton;
        var target = this.GetVisualDescendants().OfType<InputElement>()
            .FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.Ordinal) && ReferenceEquals(c.DataContext, thread));
        _ = target?.Focus();
    }

    private void OnStartReply(object? sender, RoutedEventArgs e) => Thread(sender)?.StartReply();

    private void OnCancelReply(object? sender, RoutedEventArgs e) => Thread(sender)?.CancelReply();

    private void OnPostReply(object? sender, RoutedEventArgs e) => _ = Thread(sender)?.Post(CancellationToken.None);

    private void OnRetryReply(object? sender, RoutedEventArgs e) => _ = Thread(sender)?.Retry(CancellationToken.None);
}
