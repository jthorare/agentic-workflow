namespace Aw.Sindri.Host.Endpoints;

internal sealed record SandboxGhReadResponse(int ExitCode, string Stdout, string Stderr);
