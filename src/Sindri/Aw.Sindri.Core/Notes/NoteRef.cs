namespace Aw.Sindri.Core.Notes;

/// <summary>One PR or issue reference found in a note, with where it sits in the text.</summary>
/// <param name="kind">What it points at.</param>
/// <param name="repo">"owner/repo" for a GitHub reference; null for Linear.</param>
/// <param name="number">The PR or issue number; 0 for Linear.</param>
/// <param name="key">The Linear key such as "ENG-45"; null for GitHub.</param>
/// <param name="start">The index of the first character of the reference in the text.</param>
/// <param name="length">How many characters the reference spans: the whole URL for a URL.</param>
public sealed class NoteRef(NoteRefKind kind, string? repo, int number, string? key, int start, int length)
{
    /// <summary>Gets what the reference points at.</summary>
    public NoteRefKind Kind { get; } = kind;

    /// <summary>Gets "owner/repo" for a GitHub reference; null for Linear.</summary>
    public string? Repo { get; } = repo;

    /// <summary>Gets the PR or issue number; 0 for Linear.</summary>
    public int Number { get; } = number;

    /// <summary>Gets the Linear key such as "ENG-45"; null for GitHub.</summary>
    public string? Key { get; } = key;

    /// <summary>Gets the index of the first character of the reference in the text.</summary>
    public int Start { get; } = start;

    /// <summary>Gets how many characters the reference spans.</summary>
    public int Length { get; } = length;
}
