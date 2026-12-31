namespace Aw.Hooks.Features.Protocol.Codecs;

internal sealed record CursorBaseContext(
    string RawEvent,
    string? SessionId,
    string? PromptId,
    string? Cwd,
    string? Transcript,
    string? LastText);
