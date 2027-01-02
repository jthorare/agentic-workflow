namespace Aw.Scrub;

/// <summary>One line a change added.</summary>
/// <param name="Path">The repo-relative path.</param>
/// <param name="Line">Its 1-based line number in the file at the head.</param>
/// <param name="Text">The line, without its line ending.</param>
internal sealed record AddedLine(string Path, int Line, string Text)
{
    /// <summary>Gets whether git calls the line's file binary. False when nobody asked git, which only makes <see cref="SecretScan"/> stricter.</summary>
    public bool InBinaryFile { get; init; }
}
