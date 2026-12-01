namespace Aw.Sindri.Core.Notes;

/// <summary>What a capture changed: the whole new file text and the one line it added.</summary>
/// <param name="text">The file text after the append.</param>
/// <param name="line">The line that was added, without its newline.</param>
public sealed class NoteAppendResult(string text, string line)
{
    /// <summary>Gets the file text after the append.</summary>
    public string Text { get; } = text;

    /// <summary>Gets the line that was added, without its newline.</summary>
    public string Line { get; } = line;
}
