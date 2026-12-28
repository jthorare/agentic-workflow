namespace Aw.Sindri.Core.Reviews;

/// <summary>How a custom review action's script ended (#5525 R3).</summary>
/// <param name="End">How the run ended.</param>
/// <param name="ExitCode">The exit code when it exited, otherwise -1.</param>
/// <param name="Output">What it printed on standard output.</param>
public sealed record ReviewActionRun(ReviewActionEnd End, int ExitCode, string Output);
