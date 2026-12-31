namespace Aw.Sindri.Contracts.Sandbox.Http;

/// <summary>SandboxGhReadBody on the HTTP API.</summary>
public sealed record SandboxGhReadBody(IReadOnlyList<string> Args, string? WorkingDirectory = null);
