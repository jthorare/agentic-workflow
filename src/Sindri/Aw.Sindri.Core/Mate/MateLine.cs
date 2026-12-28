namespace Aw.Sindri.Core.Mate;

/// <summary>One thing said in the Mate's conversation.</summary>
/// <param name="Seq">Its place: it never changes, and a later line has a higher one.</param>
/// <param name="Yours">True for what a person typed, false for what the Mate said.</param>
/// <param name="At">When it was said.</param>
/// <param name="Text">The text, without secrets and control characters.</param>
public sealed record MateLine(long Seq, bool Yours, DateTimeOffset At, string Text);
