namespace Aw.Scrub;

/// <summary>A place that holds a likely secret. It never holds the match.</summary>
/// <param name="Path">The repo-relative path.</param>
/// <param name="Line">The 1-based line.</param>
internal sealed record SecretFinding(string Path, int Line);
