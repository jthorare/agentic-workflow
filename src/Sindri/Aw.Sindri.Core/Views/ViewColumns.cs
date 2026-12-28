namespace Aw.Sindri.Core.Views;

/// <summary>Which columns each view indexes and where the value sits in the row's JSON (the one map the views.db migration and the in-memory store both follow).</summary>
public static class ViewColumns
{
    /// <summary>The JSON property path of <paramref name="column"/> in a row of <paramref name="view"/>, or null when the view doesn't index it.</summary>
    /// <param name="view">A <see cref="ViewNames"/> name.</param>
    /// <param name="column">The column.</param>
    /// <returns>The camel-case property names from the row's root, or null.</returns>
    public static IReadOnlyList<string>? JsonPath(string view, ViewColumn column)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (view == ViewNames.Launches && column == ViewColumn.Reason)
        {
            return ["ended", "reason"];
        }

        if (view == ViewNames.Launches && column == ViewColumn.Instance)
        {
            return ["step", "instance"];
        }

        if (BoardPath(view, column) is { } board)
        {
            return board;
        }

        var name = column switch
        {
            ViewColumn.Item => "item",
            ViewColumn.State => "state",
            ViewColumn.Repo => "repo",
            ViewColumn.Kind => "kind",
            ViewColumn.Reason or ViewColumn.Instance or ViewColumn.Board or ViewColumn.HandsOff or ViewColumn.PrimaryPr or ViewColumn.IssueKey or ViewColumn.ProjectId or ViewColumn.Reclaimable or ViewColumn.Card or ViewColumn.Target => null,
            _ => null,
        };
        return name is null
            ? null
            : view switch
            {
                ViewNames.Requests or ViewNames.Decisions when column != ViewColumn.Kind => [name],
                ViewNames.Items when column == ViewColumn.State => [name],
                ViewNames.Jobs when column != ViewColumn.Item => [name],
                ViewNames.Launches when column != ViewColumn.Kind => [name],
                ViewNames.NeedsYou when column != ViewColumn.State => ["row", name],
                ViewNames.HomeRows when column is ViewColumn.State or ViewColumn.Kind => [name],
                ViewNames.HomeLinks when column == ViewColumn.Item => ["from"],
                _ => null,
            };
    }

    // the views.db 0018 views (boards, session links, worktrees) and 0019 (card history): each column's JSON property is its camel-case name
    private static IReadOnlyList<string>? BoardPath(string view, ViewColumn column) => (view, column) switch
    {
        (ViewNames.BoardCards or ViewNames.BoardBindings, ViewColumn.Board) => ["board"],
        (ViewNames.BoardCards, ViewColumn.HandsOff) => ["handsOff"],
        (ViewNames.BoardCards or ViewNames.SessionLinks or ViewNames.Worktrees, ViewColumn.PrimaryPr) => ["primaryPr"],
        (ViewNames.BoardCards or ViewNames.SessionLinks, ViewColumn.IssueKey) => ["issueKey"],
        (ViewNames.SessionLinks, ViewColumn.ProjectId) => ["projectId"],
        (ViewNames.Worktrees, ViewColumn.Repo) => ["repo"],
        (ViewNames.Worktrees, ViewColumn.Reclaimable) => ["reclaimable"],
        (ViewNames.InboxTriage, ViewColumn.State) => ["state"],
        (ViewNames.BoardCardReplies, ViewColumn.Card) => ["card"],
        (ViewNames.BoardCardHistory, ViewColumn.Card) => ["card"],
        (ViewNames.BoardCardHistory, ViewColumn.Target) => ["target"],
        _ => null,
    };
}
