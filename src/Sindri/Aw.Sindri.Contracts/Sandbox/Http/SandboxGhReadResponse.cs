namespace Aw.Sindri.Contracts.Sandbox.Http;

/// <summary>What one allowed 'gh' read printed.</summary>
/// <param name="ExitCode">gh's exit code.</param>
/// <param name="Stdout">Its standard output.</param>
/// <param name="Stderr">Its standard error.</param>
public sealed record SandboxGhReadResponse(int ExitCode, string Stdout, string Stderr);
