namespace Aw.Meta.Core.HookCosts;

/// <summary>Reads a session file's text into records. A line it can't use is left out and counted, never guessed at.</summary>
public static class HookCostLines
{
    /// <summary>The longest line read, in bytes. A record is about 150 bytes.</summary>
    public const int MaxLineBytes = 4096;

    /// <summary>Parses the text of one session file.</summary>
    /// <param name="text">The file's text.</param>
    /// <returns>The records in file order, and the count of lines left out: a last line with no line end, a line over 4 KiB, a line that is not a version 1 record.</returns>
    public static HookCostBatch Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        throw new NotSupportedException("red: reading a session file is not built yet");
    }
}
