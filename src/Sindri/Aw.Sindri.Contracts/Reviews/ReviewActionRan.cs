namespace Aw.Sindri.Contracts.Reviews;

/// <summary>How a custom review action ended (#5525 R3); the API always answers 200 with these fields.</summary>
/// <param name="Ran">True when the script exited on its own.</param>
/// <param name="ExitCode">The exit code; -1 when it didn't run to the end.</param>
/// <param name="TimedOut">True when it ran past 60 s and was killed.</param>
/// <param name="Output">The last 4,000 characters it printed.</param>
public sealed record ReviewActionRan(bool Ran, int ExitCode, bool TimedOut, string Output);
