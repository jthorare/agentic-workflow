using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Views.Linear;

#pragma warning disable MA0182 // why: LinearIssueSheetView.axaml places it, which the analyzer cannot see
/// <summary>
/// An issue's comments as threads: the buttons call their thread's view model, ⌘Enter (Ctrl+Enter elsewhere) in a reply box posts it, and the focus a thread asks for lands on
/// its reply box (just opened) or back on its Reply button (posted or cancelled), the button only when the owner isn't somewhere else by then (<see cref="LinearFocus"/>).
/// </summary>
internal sealed partial class ThreadedCommentPanel : UserControl
{
    private const string Card = "CommentThread";
    private const string ReplyBox = "ThreadReplyBox";
    private const string ReplyButton = "ThreadReplyButton";

    // ⌘ on macOS, Ctrl elsewhere, as the shell window reads it.
    private static readonly KeyModifiers _command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    private ThreadedCommentPanelViewModel? _panel;

    public ThreadedCommentPanel()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnReplyKeyDown, RoutingStrategies.Tunnel);   // the box takes Enter itself, so ⌘Enter is read on the way down
        AddHandler(GotFocusEvent, OnThreadGotFocus, handledEventsToo: true);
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

    // The thread whose card holds focus is the one a re-read must not move.
    private void OnThreadGotFocus(object? sender, FocusChangedEventArgs e)
    {
        var card = (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(c => string.Equals(c.Name, Card, StringComparison.Ordinal));
        if (_panel is { } panel && Thread(card) is { } thread)
        {
            panel.Focused = thread;
        }
    }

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

    // Opening the box is the owner's own click, so it always takes focus. The button gets it back only from inside this thread or from nowhere.
    private void Focus(CommentThreadViewModel thread, CommentThreadFocus where)
    {
        if (where == CommentThreadFocus.ReplyBox || LinearFocus.MayMove(this, Part(thread, Card)))
        {
            _ = Part(thread, where == CommentThreadFocus.ReplyBox ? ReplyBox : ReplyButton)?.Focus();
        }
    }

    // A thread's own card, box or button: the one named so whose data context is the thread.
    private InputElement? Part(CommentThreadViewModel thread, string name) =>
        this.GetVisualDescendants().OfType<InputElement>().FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.Ordinal) && ReferenceEquals(c.DataContext, thread));

    private void OnStartReply(object? sender, RoutedEventArgs e) => Thread(sender)?.StartReply();

    private void OnCancelReply(object? sender, RoutedEventArgs e) => Thread(sender)?.CancelReply();

    private void OnDiscardReply(object? sender, RoutedEventArgs e) => Thread(sender)?.DiscardReply();

    private void OnPostReply(object? sender, RoutedEventArgs e) => _ = Thread(sender)?.Post(CancellationToken.None);

    private void OnRetryReply(object? sender, RoutedEventArgs e) => _ = Thread(sender)?.Retry(CancellationToken.None);
}
