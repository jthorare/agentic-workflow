namespace Aw.RemoteLink.Tests.Scripts;

/// <summary>What one command did under a shell.</summary>
/// <param name="ExitCode">The exit code.</param>
/// <param name="Stdout">Standard output without the final newline.</param>
/// <param name="Stderr">Standard error.</param>
internal sealed record ScriptRun(int ExitCode, string Stdout, string Stderr);
