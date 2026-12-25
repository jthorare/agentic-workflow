using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Views.Reviews;

/// <summary>Comments on lines and the send buttons (issue 3099). In a review box, Cmd+Enter (Ctrl+Enter) sends as a comment and Esc leaves a line's comment.</summary>
internal sealed partial class ReviewPageView
{
    // why: tunnel, because the text box takes Enter before it bubbles here
    private void HookReview() => AddHandler(KeyDownEvent, OnReviewKey, RoutingStrategies.Tunnel);

    private void OnReviewKey(object? sender, KeyEventArgs e)
    {
        if (e.Source is not TextBox box || !(string.Equals(box.Name, "ReviewCommentBox", StringComparison.Ordinal) || string.Equals(box.Name, "ReviewBodyText", StringComparison.Ordinal)))
        {
            return;
        }

        if (e.Key == Key.Enter && e.KeyModifiers is KeyModifiers.Meta or KeyModifiers.Control)
        {
            e.Handled = true;
            _ = Page?.SendReview("comment", CancellationToken.None);
        }
        else if (e.Key == Key.Escape && box.DataContext is ReviewDraftCommentViewModel comment)
        {
            e.Handled = true;
            Page?.LeaveComment(comment);
        }
    }

    private void OnComment(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ReviewDiffLineViewModel line })
        {
            Page?.Comment(line);
        }
    }

    private void OnRemoveComment(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ReviewDraftCommentViewModel comment })
        {
            var adrift = comment.On is null;
            Page?.RemoveComment(comment);
            if (adrift)
            {
                _ = this.FindControl<TextBox>("ReviewBodyText")?.Focus(NavigationMethod.Tab);
            }
        }
    }

    private void OnRerunChecks(object? sender, RoutedEventArgs e) => _ = Page?.RerunChecks(CancellationToken.None);

    private void OnSendReview(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string verdict })
        {
            _ = Page?.SendReview(verdict, CancellationToken.None);
        }
    }
}
