namespace Aw.RemoteLink.Core;

/// <summary>What one command on the computer did.</summary>
/// <param name="ExitCode">The exit code; -1 when it didn't finish.</param>
/// <param name="Stdout">What it wrote on standard output. Never put in a message: a pair answer holds the code.</param>
/// <param name="Stderr">What it wrote on standard error.</param>
/// <param name="TimedOut">True when it didn't finish within the limit.</param>
public sealed record SshRun(int ExitCode, string Stdout, string Stderr, bool TimedOut = false);
