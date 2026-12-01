namespace Aw.Sindri.Core.Notes;

/// <summary>Finds the PRs and issues a note mentions (notes page spec §4.7), the part that needs no store: the app draws each as a chip with its live state.</summary>
public static class NoteRefs
{
    /// <summary>Finds every reference, in text order.</summary>
    /// <param name="text">The note's Markdown.</param>
    /// <param name="defaultRepo">"owner/repo" that a bare "#12" means, or null to skip bare numbers.</param>
    /// <returns>
    /// GitHub /pull/ and /issues/ URLs (a trailing /files or #anchor is part of the span), "owner/repo#12", "#12" with a default repo, Linear keys and linear.app issue URLs.
    /// Code fences, inline code and the inside of a [[link]] are skipped.
    /// </returns>
    public static IReadOnlyList<NoteRef> Parse(string text, string? defaultRepo = null) =>
        throw new NotSupportedException();

    /// <summary>Swaps the text of one line for a reference, keeping its indent, list marker and task box.</summary>
    /// <param name="text">The note's Markdown.</param>
    /// <param name="lineIndex">The 0-based line, lines split on "\n".</param>
    /// <param name="newRef">What the line becomes, for example "ENG-45"; one line, not blank.</param>
    /// <returns>The new text, or null when the line does not exist or <paramref name="newRef"/> is blank or has a line break.</returns>
    public static string? ReplaceLine(string text, int lineIndex, string newRef) =>
        throw new NotSupportedException();
}
