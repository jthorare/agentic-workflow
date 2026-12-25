namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One line of a hunk (review page spec §6.4): a list item whose name reads "line 42, added: text".</summary>
internal sealed class ReviewDiffLineViewModel : ObservableObject
{
    internal ReviewDiffLineViewModel(ReviewDiffLineKind kind, int? oldNumber, int? newNumber, string text, string path)
    {
        (Kind, OldNumber, NewNumber, Text, Path) = (kind, oldNumber, newNumber, text, path);
        CommentName = Labels.ReviewCommentOn(newNumber ?? 0);
        Sign = kind switch
        {
            ReviewDiffLineKind.Added => "+",
            ReviewDiffLineKind.Removed => "-",
            ReviewDiffLineKind.Context => string.Empty,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, message: null),
        };
        AutomationName = Labels.ReviewLineName(Number, kind, text);
        Key = path + ":" + Sign + Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The unsent comment on this line; null for none.</summary>
    public ReviewDraftCommentViewModel? Comment { get; set => Set(ref field, value); }

    /// <summary>The file.</summary>
    public string Path { get; }

    /// <summary>True for a line of the head's version: GitHub takes comments there only.</summary>
    public bool CanComment => NewNumber is not null;

    /// <summary>The comment button's name: "Comment on line 12".</summary>
    public string CommentName { get; }

    /// <summary>Context, added or removed.</summary>
    public ReviewDiffLineKind Kind { get; }

    /// <summary>The line number in the old file; null for an added line.</summary>
    public int? OldNumber { get; }

    /// <summary>The line number in the new file; null for a removed line.</summary>
    public int? NewNumber { get; }

    /// <summary>The number the line is named by: the old one for a removed line, else the new one.</summary>
    public int Number => (Kind == ReviewDiffLineKind.Removed ? OldNumber : NewNumber) ?? 0;

    /// <summary>"+", "-" or empty: added and removed lines never rely on color alone.</summary>
    public string Sign { get; }

    /// <summary>The line's text.</summary>
    public string Text { get; }

    /// <summary>The focus key: "path:+11" added, "path:-11" removed, "path:10" unchanged.</summary>
    public string Key { get; }

    /// <summary>True for an added line (drawn on the success tint, with its "+").</summary>
    public bool IsAdded => Kind == ReviewDiffLineKind.Added;

    /// <summary>True for a removed line (drawn on the error tint, with its "-").</summary>
    public bool IsRemoved => Kind == ReviewDiffLineKind.Removed;

    /// <summary>The screen-reader name.</summary>
    public string AutomationName { get; }
}
