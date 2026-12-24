namespace Aw.Sindri.Features.RunReviewAction;

/// <summary>How a custom action ended (#5525 R3): always 200 with these fields; a script that exits non-zero is an answer, not an error.</summary>
/// <param name="Ran">True when the script exited on its own; false when it timed out, was cancelled or the shell was missing.</param>
/// <param name="ExitCode">The exit code; -1 when <paramref name="Ran"/> is false.</param>
/// <param name="TimedOut">True when it ran past the 60 s limit and was killed.</param>
/// <param name="Output">The last 4,000 characters of what it printed on standard output.</param>
public sealed record RunReviewActionResponse(bool Ran, int ExitCode, bool TimedOut, string Output);
