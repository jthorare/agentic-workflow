namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>One comment on the issue sheet. An age tick re-words it in place, so a text selection and a focused link in it stay (#3347).</summary>
internal sealed class LinearCommentViewModel : ObservableObject
{
    private readonly DateTimeOffset _createdAt;

    /// <summary>A comment, its age worded as of <paramref name="now"/>.</summary>
    /// <param name="author">Who wrote it.</param>
    /// <param name="createdAt">When it was written.</param>
    /// <param name="now">The time the age counts to.</param>
    /// <param name="lines">The body, a line each.</param>
    /// <param name="fromSindri">True when Sindri wrote it.</param>
    internal LinearCommentViewModel(string author, DateTimeOffset createdAt, DateTimeOffset now, IReadOnlyList<LinearTextLine> lines, bool fromSindri)
    {
        (Author, _createdAt, Lines, FromSindri) = (author, createdAt, lines, fromSindri);
        When = Labels.AgoWords(now - createdAt);
    }

    /// <summary>Who wrote it.</summary>
    public string Author { get; }

    /// <summary>How long ago, in words ("30m ago").</summary>
    public string When
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(Heading));
        }
    } = string.Empty;

    /// <summary>The body, a line each.</summary>
    public IReadOnlyList<LinearTextLine> Lines { get; }

    /// <summary>True when Sindri wrote it.</summary>
    public bool FromSindri { get; }

    /// <summary>The comment's heading as read aloud: "Sam Lee, 30m ago".</summary>
    public string Heading => Author + ", " + When;

    /// <summary>Words the age again.</summary>
    /// <param name="now">The time the age counts to.</param>
    internal void Age(DateTimeOffset now)
    {
        var words = Labels.AgoWords(now - _createdAt);
        if (!string.Equals(words, When, StringComparison.Ordinal))
        {
            When = words;
        }
    }
}
