namespace Aw.Transcripts.Core.Messages;

/// <summary>One message of a session as it was said: one transcript line with text, never joined with the next.</summary>
/// <param name="Seq">Where the line starts in the file, in bytes; for Antigravity, the step's index plus one. It never changes while the file grows, and a later message has a higher one.</param>
/// <param name="FromHuman">True for what a person typed, false for what the agent said.</param>
/// <param name="At">When it was said.</param>
/// <param name="Text">The scrubbed text.</param>
public sealed record SessionMessage(long Seq, bool FromHuman, DateTimeOffset At, string Text);
