namespace Aw.Sindri.Host.Endpoints;

/// <summary>Only grant needs the digest returned by preview. The server resolves the target from the workflow.</summary>
internal sealed record SkillPushBody(string? Node, string? Action, string? Digest = null);
