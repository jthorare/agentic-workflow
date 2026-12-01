namespace Aw.Sindri.Core.Notes;

/// <summary>One <c language="text">[[target]]</c>, <c language="text">[[target|alias]]</c> or <c language="text">[[target#heading]]</c> link in a note's text.</summary>
/// <param name="target">The note, PR, issue or file the link names.</param>
/// <param name="alias">The shown text after the bar, or null.</param>
/// <param name="heading">The heading after the hash, or null.</param>
/// <param name="start">The index of the first <c language="text">[</c>.</param>
/// <param name="length">The length of the whole link, brackets included.</param>
public sealed class NoteLink(string target, string? alias, string? heading, int start, int length)
{
    /// <summary>Gets the note, PR, issue or file the link names.</summary>
    public string Target { get; } = target;

    /// <summary>Gets the shown text after the bar, or null.</summary>
    public string? Alias { get; } = alias;

    /// <summary>Gets the heading after the hash, or null.</summary>
    public string? Heading { get; } = heading;

    /// <summary>Gets the index of the first <c language="text">[</c>.</summary>
    public int Start { get; } = start;

    /// <summary>Gets the length of the whole link, brackets included.</summary>
    public int Length { get; } = length;
}
