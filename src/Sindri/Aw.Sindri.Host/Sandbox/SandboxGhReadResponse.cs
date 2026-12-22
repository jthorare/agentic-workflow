namespace Aw.Sindri.Host.Sandbox;

internal sealed record SandboxGhReadResponse(int ExitCode, string Stdout, string Stderr);
