namespace Aw.Sindri.Core.HomeReads;

/// <summary>A clarification a person asked for on a decision (issue 5251). It is kept with the decision; the question stays open and nothing is sent to the run.</summary>
/// <param name="Text">What they want to know, scrubbed.</param>
/// <param name="By">Who asked, as the timeline shows it.</param>
/// <param name="At">When.</param>
public sealed record HomeClarification(string Text, string By, DateTimeOffset At);
