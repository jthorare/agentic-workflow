using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Views.Linear;

#pragma warning disable MA0182 // why: ShellView.axaml places it in a Deferred template, which the analyzer cannot see
/// <summary>
/// A Linear issue's sheet inside the shell's sheet: its buttons call the view model, ⌘S (Ctrl+S elsewhere) saves, ⌘Enter in the comment box posts, and the focus the view model asks for lands on the title,
/// the conflict banner or Keep editing. An answer (a posted comment, an applied save) moves focus only when the owner isn't somewhere else by then (<see cref="LinearFocus"/>).
/// </summary>
internal sealed partial class LinearIssueSheetView : UserControl
{
    // ⌘ on macOS, Ctrl elsewhere, as the shell window reads it.
    private static readonly KeyModifiers _command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    private LinearIssueSheetViewModel? _sheet;

    public LinearIssueSheetView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnCommentKeyDown, RoutingStrategies.Tunnel);   // the box takes Enter itself, so ⌘Enter is read on the way down
    }

    private LinearIssueSheetViewModel? Sheet => DataContext as LinearIssueSheetViewModel;

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        _sheet?.FocusRequested -= OnFocusRequested;
        _sheet = Sheet;
        _sheet?.FocusRequested += OnFocusRequested;

        base.OnDataContextChanged(e);
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.S && e.KeyModifiers == _command && Sheet is { CanSave: true } sheet)
        {
            e.Handled = true;
            _ = sheet.Save(CancellationToken.None);
        }
    }

    private void OnCommentKeyDown(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && e.Key == Key.Enter && e.KeyModifiers == _command && Sheet is { CanPost: true } sheet
            && e.Source is Visual source && source.FindAncestorOfType<TextBox>(includeSelf: true) is { } box && string.Equals(box.Name, "IssueCommentBox", StringComparison.Ordinal))
        {
            e.Handled = true;
            _ = sheet.Post(CancellationToken.None);
        }
    }

    private void OnFocusRequested(object? sender, ValueEventArgs<LinearIssueFocus> e) =>
        Dispatcher.UIThread.Post(() => Focus(e.Value), DispatcherPriority.Loaded);

    private void Focus(LinearIssueFocus where)
    {
        if (!MayMove(where))
        {
            return;
        }

        _ = Target(where)?.Focus();
    }

    private InputElement? Target(LinearIssueFocus where) => where switch
    {
        LinearIssueFocus.Title or LinearIssueFocus.Form => this.FindControl<TextBox>("IssueTitleBox"),
        LinearIssueFocus.Banner => this.FindControl<Border>("IssueConflict"),
        LinearIssueFocus.KeepEditing => this.FindControl<Button>("IssueKeepEditing"),
        LinearIssueFocus.CommentBox => this.FindControl<TextBox>("IssueCommentBox"),
        LinearIssueFocus.ReadRetry => RetryTarget(),
        LinearIssueFocus.Sheet => SheetTarget(),
        _ => null,
    };

    private Button? RetryTarget() => Sheet switch
    {
        { CanRetryRead: true } => this.FindControl<Button>("IssueReadRetry"),
        { CanRetryNote: true } => this.FindControl<Button>("IssueNoteRetry"),
        _ => null,
    };

    private InputElement? SheetTarget() =>
        this.FindControl<TextBox>("IssueTitleBox") is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } titleBox
            ? titleBox
            : this.FindControl<Border>("IssueTitle") is { IsEffectivelyVisible: true } title
                ? title
                : FirstFocusable(Part("IssueBody"));

    private static InputElement? FirstFocusable(Visual? root) =>
        root?.GetVisualDescendants().OfType<InputElement>().FirstOrDefault(static e => e.Focusable && e.IsEffectivelyVisible && e.IsEffectivelyEnabled);

    // Only the answers wait for their turn: the other places are asked for by the owner's own key or click, or by a conflict that needs an answer.
    private bool MayMove(LinearIssueFocus where) => where switch
    {
        LinearIssueFocus.Title => LinearFocus.MayMove(this, Part("IssueTitleEdit"), Part("IssueEditFields"), Part("IssueDescriptionBox"), Part("IssueConflict"), Part("IssueFooter")),
        LinearIssueFocus.CommentBox => LinearFocus.MayMove(this, Part("IssueCommentEdit")),
        LinearIssueFocus.Form or LinearIssueFocus.Banner or LinearIssueFocus.KeepEditing => true,
        LinearIssueFocus.ReadRetry or LinearIssueFocus.Sheet => LinearFocus.MayMove(this, Part("IssueProblem"), Part("IssueNoteBar")),
        _ => true,
    };

    private Control? Part(string name) => this.FindControl<Control>(name);

    private void OnOpenInLinear(object? sender, RoutedEventArgs e) => _ = Sheet?.OpenInLinear(CancellationToken.None);

    private void OnRetryRead(object? sender, RoutedEventArgs e) => _ = Sheet?.RetryRead(CancellationToken.None);

    private void OnOpenPr(object? sender, RoutedEventArgs e) => Sheet?.OpenPr();

    private void OnListBoards(object? sender, RoutedEventArgs e) => _ = Sheet?.ListBoardsForIssue(CancellationToken.None);

    private void OnAddToBoard(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: BoardRowView board })
        {
            _ = Sheet?.AddToBoard(board, CancellationToken.None);
        }
    }

    private void OnSave(object? sender, RoutedEventArgs e) => _ = Sheet?.Save(CancellationToken.None);

    private void OnRetry(object? sender, RoutedEventArgs e) => _ = Sheet?.Retry(CancellationToken.None);

    private void OnPostComment(object? sender, RoutedEventArgs e) => _ = Sheet?.Post(CancellationToken.None);

    private void OnRetryComment(object? sender, RoutedEventArgs e) => _ = Sheet?.RetryComment(CancellationToken.None);

    private void OnDiscardComment(object? sender, RoutedEventArgs e) => Sheet?.DiscardComment();

    private void OnConnect(object? sender, RoutedEventArgs e) => Sheet?.Connect();

    private void OnUseLinearsAll(object? sender, RoutedEventArgs e) => Sheet?.UseLinearsForAll();

    private void OnSaveMine(object? sender, RoutedEventArgs e) => _ = Sheet?.SaveMineAnyway(CancellationToken.None);

    private void OnKeepEditing(object? sender, RoutedEventArgs e) => Sheet?.KeepEditing();

    private void OnDiscard(object? sender, RoutedEventArgs e) => Sheet?.Discard();

    private void OnUseLinears(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: LinearConflictRowViewModel row })
        {
            row.UseLinears();
        }
    }
}
