namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// Turns what a Cmd+click (Ctrl+click off macOS) landed on into a citation (#5525 R3). The view passes the data contexts from the clicked element up to the page; the first one that is a diff line,
/// file, tree file, CI check or conversation line gives the citation. The view model holds no control, so a test builds the chain by hand.
/// </summary>
internal static class ReviewCitationTargets
{
    /// <summary>The citation for the nearest thing in the chain, or null when nothing in it is citable.</summary>
    /// <param name="chain">Data contexts, the clicked element's first.</param>
    /// <returns>The citation text.</returns>
    internal static string? Of(IEnumerable<object?> chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        var seenConversationLine = default(ReviewPanelLine);
        foreach (var context in chain)
        {
            switch (context)
            {
                case ReviewDiffLineViewModel line:
                    return ReviewCitations.Line(PathOf(line.Key), line.Number, line.Kind == ReviewDiffLineKind.Removed ? "old" : "new", line.Text);
                case ReviewDiffFileViewModel file:
                    return ReviewCitations.File(file.Path);
                case ReviewTreeRowViewModel { IsFile: true } row:
                    return ReviewCitations.File(row.Path);
                case ReviewCheckRowViewModel check:
                    return ReviewCitations.Check(check.Title, check.StatusWord);
                case ReviewPanelLine panelLine:
                    seenConversationLine = panelLine;
                    break;
                case ReviewPanelViewModel { Id: "conversation" } when seenConversationLine is { } comment:
                    return ReviewCitations.Comment(comment.Primary, comment.Secondary);
                default:
                    break;
            }
        }

        return null;
    }

    // why: a line's key is "path:+42"; the path is everything before the last colon
    private static string PathOf(string key) => key[..Math.Max(0, key.LastIndexOf(':'))];
}
