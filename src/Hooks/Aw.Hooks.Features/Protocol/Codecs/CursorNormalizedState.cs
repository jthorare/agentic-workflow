using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol.Codecs;

internal sealed record CursorNormalizedState(
    HookEventKind EventKind,
    string CanonicalEventName,
    string RawEventName,
    string? SessionId,
    string? PromptId,
    string? Cwd,
    string? CanonicalTranscriptPath,
    string? ToolName,
    string? Command,
    string? ErrorMessage,
    bool IsInterrupt,
    string? LastAssistantMessage,
    bool StopHookActive);
