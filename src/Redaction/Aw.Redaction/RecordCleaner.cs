namespace Aw.Redaction;

/// <summary>
/// Takes secrets out of a record before it is saved: a header, an address, a form, a JSON body, the words of a page or the last lines of a
/// program. It is stricter than <see cref="Redactor"/> alone, because a saved record stays: a value goes by its name as well as by its shape.
/// A text it can't finish within the time limit comes back as the blocked placeholder, never as it was.
/// </summary>
public sealed class RecordCleaner
{
    private readonly IRedactor _redactor;

    /// <summary>A cleaner on a redactor.</summary>
    /// <param name="redactor">Knows the shapes of secrets and the names that hold one.</param>
    public RecordCleaner(IRedactor redactor) => _redactor = redactor;

    /// <summary>The cleaner on the built-in rules.</summary>
    public static RecordCleaner Default { get; } = new(Redactor.Default);

    /// <summary>Free text: the words of a page, a person's note, one message.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The clean text.</returns>
    public Cleaned Text(string text) => throw new NotSupportedException(_redactor.ToString());

    /// <summary>The last lines of a program. They are cleaned as one text, so a key of many lines goes too.</summary>
    /// <param name="lines">The lines, oldest first.</param>
    /// <returns>The clean text.</returns>
    public Cleaned Lines(IReadOnlyList<string> lines) => throw new NotSupportedException();

    /// <summary>One header. Only a header that is known to hold no secret keeps its value; a cookie keeps its names.</summary>
    /// <param name="name">The header's name.</param>
    /// <param name="value">Its value.</param>
    /// <returns><c>name: value</c>, clean.</returns>
    public Cleaned Header(string name, string value) => throw new NotSupportedException();

    /// <summary>An address. The sign-in in front of the host goes, and so does a secret value of the query or the fragment.</summary>
    /// <param name="url">The address, whole or from the path on.</param>
    /// <returns>The clean address.</returns>
    public Cleaned Url(string url) => throw new NotSupportedException();

    /// <summary>A query or a form body, <c>a=1&amp;b=2</c>. Every name stays; a secret value goes.</summary>
    /// <param name="pairs">The pairs, without a leading <c>?</c>.</param>
    /// <returns>The clean pairs.</returns>
    public Cleaned Form(string pairs) => throw new NotSupportedException();

    /// <summary>A JSON body. A field goes by its name, whatever it holds, or by the shape of its value. What is no JSON is cleaned as text.</summary>
    /// <param name="json">The body.</param>
    /// <returns>The clean body.</returns>
    public Cleaned Json(string json) => throw new NotSupportedException();
}
