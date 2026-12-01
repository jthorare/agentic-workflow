namespace Aw.Sindri.Core.Notes;

/// <summary>One plain-text mention of a note's title in another note: a span of its text.</summary>
/// <param name="start">The index of the mention's first character.</param>
/// <param name="length">The mention's length.</param>
public sealed class NoteMention(int start, int length)
{
    /// <summary>Gets the index of the mention's first character.</summary>
    public int Start { get; } = start;

    /// <summary>Gets the mention's length.</summary>
    public int Length { get; } = length;
}
