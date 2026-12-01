namespace Aw.Sindri.Core.Notes;

/// <summary>The pure half of a capture: adds one line under the "Captured" heading of a daily note.</summary>
public static class NoteAppend
{
    /// <summary>Adds <paramref name="line"/> under "## Captured" in <paramref name="fileText"/>.</summary>
    /// <param name="fileText">The current text of today's note; empty when the file does not exist yet.</param>
    /// <param name="date">The day of the note, from the caller's clock.</param>
    /// <param name="time">The time stamp of the line, from the caller's clock.</param>
    /// <param name="line">What the person typed; a leading "[ ]" makes it a task.</param>
    /// <returns>The new text and the added line, or null when the line is empty or spans several lines.</returns>
    public static NoteAppendResult? Apply(string fileText, DateOnly date, TimeOnly time, string line) =>
        throw new NotSupportedException();
}
