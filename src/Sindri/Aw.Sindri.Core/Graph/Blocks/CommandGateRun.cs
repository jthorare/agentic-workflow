namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>How a 'command_gate' command ended.</summary>
/// <param name="ExitCode">The exit code; -1 when the command timed out.</param>
/// <param name="Stdout">The end of its standard output, cut to the stored-output cap.</param>
/// <param name="Stderr">The end of its standard error, cut to the same cap.</param>
/// <param name="TimedOut">True when the timeout killed it.</param>
public sealed record CommandGateRun(int ExitCode, string Stdout, string Stderr, bool TimedOut = false);
