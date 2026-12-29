namespace Aw.Forge.Core.Pulls;

/// <summary>The lines of a check's log that explain its failure: the first failures, then the end of the log. Redacted, untrusted text.</summary>
/// <param name="Lines">The lines. A line "..." stands for lines left out; " [cut] " for the middle of a long line.</param>
/// <param name="MoreFailures">How many failing lines of the log are not in <paramref name="Lines"/>.</param>
/// <param name="Cut">Whether anything of the log was left out.</param>
public sealed record CheckExcerpt(string Lines, int MoreFailures, bool Cut);
