using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Views.Reviews;

/// <summary>The send buttons (issue 3099). In the review's text box, Cmd+Enter (Ctrl+Enter) sends it as a comment.</summary>
internal sealed partial class ReviewPageView
{
    // why: tunnel, because the text box takes Enter before it bubbles here
    private void HookReview() => AddHandler(KeyDownEvent, OnReviewKey, RoutingStrategies.Tunnel);

    private void OnReviewKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers is KeyModifiers.Meta or KeyModifiers.Control && e.Source is TextBox box && string.Equals(box.Name, "ReviewBodyText", StringComparison.Ordinal))
        {
            e.Handled = true;
            _ = Page?.SendReview("comment", CancellationToken.None);
        }
    }

    private void OnSendReview(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string verdict })
        {
            _ = Page?.SendReview(verdict, CancellationToken.None);
        }
    }
}
