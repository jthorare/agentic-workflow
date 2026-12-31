namespace Aw.Hooks.Features.Protocol.Codecs;

internal sealed record AntigravityNormalized(
    string RawEvent,
    string CanonicalEvent,
    string? SessionId,
    string? Cwd,
    string? OrigTool,
    string? NormTool,
    string? Command,
    string? Prompt,
    bool StopActive,
    string? ErrorText);
