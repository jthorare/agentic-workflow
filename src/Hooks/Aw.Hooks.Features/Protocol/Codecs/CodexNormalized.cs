namespace Aw.Hooks.Features.Protocol.Codecs;

internal sealed record CodexNormalized(
    string RawEvent,
    string? NormTool,
    bool IsShell,
    bool IsAgent,
    string? Command,
    bool DropTranscript,
    bool ToolFailed,
    string? ErrorText);
