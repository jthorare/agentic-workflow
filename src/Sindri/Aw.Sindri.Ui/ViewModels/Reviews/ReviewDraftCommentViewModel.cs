using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>An unsent comment on one line (issue 3099), shown under its line.</summary>
internal sealed class ReviewDraftCommentViewModel : ObservableObject
{
    internal ReviewDraftCommentViewModel(ReviewDraftCommentPrefs stored) =>
        (Path, Line, Code, Body, Around, Head) = (stored.Path, stored.Line, stored.Code, stored.Body, stored.Around, stored.Head);

    /// <summary>The file.</summary>
    public string Path { get; }

    /// <summary>The line in the head's version.</summary>
    public int Line { get; private set; }

    /// <summary>The line's text.</summary>
    public string Code { get; }

    /// <summary>The text of its neighbours (<see cref="ReviewDraftCommentPrefs"/>).</summary>
    internal string? Around { get; }

    /// <summary>The head commit its line was last found at.</summary>
    internal string? Head { get; set; }

    /// <summary>"src/A.cs:12".</summary>
    public string Place => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Path}:{Line}");

    /// <summary>The person's text.</summary>
    public string Body
    {
        get;
        set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, value ?? string.Empty);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    } = string.Empty;

    /// <summary>True when there are words to send.</summary>
    internal bool IsWritten => !string.IsNullOrWhiteSpace(Body);

    /// <summary>The diff line it stands under; null when the diff has no such line.</summary>
    internal ReviewDiffLineViewModel? On { get; private set; }

    /// <summary>The text changed.</summary>
    internal event EventHandler? Changed;

    internal ReviewDraftCommentPrefs Stored() => new(Path, Line, Code, Body, Around, Head);

    /// <summary>Puts the comment under <paramref name="line"/>, or under none.</summary>
    internal void Put(ReviewDiffLineViewModel? line)
    {
        if (On is not null)
        {
            On.Comment = null;
        }

        On = line;
        if (line is not null)
        {
            (Line, line.Comment) = (line.NewNumber ?? Line, this);
        }
    }
}
