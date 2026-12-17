namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>
/// Which optional columns a since-you-looked group shows (#5228). A column shows when one shown row of the group has a value for it, and every row of the
/// group gets the same answer: a group where no row has a project gives the project column's room back, and the columns of its rows still line up.
/// </summary>
/// <param name="State">The state chip's column.</param>
/// <param name="Note">The note's column (a mention, "moved twice").</param>
/// <param name="Priority">The priority chip's column.</param>
/// <param name="Project">The project chip's column.</param>
/// <param name="Assignee">The assignee's initials column.</param>
internal sealed record LinearSinceColumns(bool State, bool Note, bool Priority, bool Project, bool Assignee)
{
    /// <summary>Every column: what a row shows until its group has looked at its rows.</summary>
    internal static LinearSinceColumns All { get; } = new(State: true, Note: true, Priority: true, Project: true, Assignee: true);

    /// <summary>The columns a set of rows needs.</summary>
    /// <param name="rows">The rows the group shows.</param>
    /// <returns>One answer for all of them.</returns>
    internal static LinearSinceColumns Of(IReadOnlyCollection<LinearSinceRowViewModel> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return new(
            State: rows.Any(static r => r.HasStateChip),
            Note: rows.Any(static r => r.HasNote),
            Priority: rows.Any(static r => r.HasPriorityChip),
            Project: rows.Any(static r => r.HasProject),
            Assignee: rows.Any(static r => r.HasInitials));
    }
}
