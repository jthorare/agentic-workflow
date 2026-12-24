namespace Aw.Sindri.Host.Endpoints;

internal sealed record SandboxGhReadBody(IReadOnlyList<string> Args, string? WorkingDirectory = null);
