using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>What a fix task or a comment is about: a failed check, a requirement nobody covers, or a line of the diff.</summary>
/// <param name="Kind">check, requirement or line.</param>
/// <param name="Title">Its name; a line's file.</param>
/// <param name="Text">What the box starts with.</param>
internal sealed record ReviewFixSource(string Kind, string Title, string Text)
{
    internal string? SourceId { get; init; }

    /// <summary>Gets the lines of the file that can be chosen, for a line.</summary>
    internal IReadOnlyList<ReviewDiffLineViewModel> Lines { get; init; } = [];

    /// <summary>Gets which of them was tapped.</summary>
    internal int At { get; init; }
}
