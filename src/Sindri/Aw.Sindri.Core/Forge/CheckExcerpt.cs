namespace Aw.Sindri.Core.Forge;

/// <summary>The lines of a check's log that explain its failure, as the forge port picked them. Redacted, untrusted text.</summary>
/// <param name="Lines">The lines; "..." stands for lines left out and " [cut] " for the middle of a long line.</param>
/// <param name="MoreFailures">How many failing lines of the log are not in <paramref name="Lines"/>.</param>
/// <param name="Cut">Whether anything of the log was left out.</param>
public sealed record CheckExcerpt(string Lines, int MoreFailures, bool Cut);
