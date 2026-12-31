using System.Text.Json;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Features.Protocol.Codecs;

/// <summary>
/// Cursor Agent protocol codec matching 'config/hooks/adapters/cursor.sh':
/// normalizes Cursor's camelCase events, reads last assistant text from transcripts on 'stop',
/// never reads transcripts on 'afterAgentResponse', and always exits 0 with valid JSON.
/// </summary>
/// <param name="json">Depth-bounded JSON engine.</param>
/// <param name="failOpen">Fail-open log writer.</param>
/// <param name="files">Filesystem port for reading transcript tails.</param>
/// <param name="env">Environment port for 'CURSOR_PROJECT_DIR' and 'CURSOR_TRANSCRIPT_PATH'.</param>
public sealed class CursorCodec(IHookJsonEngine json, IFailOpenLogWriter failOpen, IHookFilesystem files, IHookEnvironment env) : IHookProtocolCodec
{
    private readonly IHookJsonEngine _json = json;
    private readonly IFailOpenLogWriter _failOpen = failOpen;
    private readonly IHookFilesystem _files = files;
    private readonly IHookEnvironment _env = env;

    /// <inheritdoc />
    public ProviderKind Provider => ProviderKind.Cursor;

    /// <inheritdoc />
    public HookEnvelope Decode(string rawInput, HookExecutionOptions options) =>
        CodecJson.DecodePayload(rawInput, options, _json, _failOpen, BuildEnvelope);

    private HookEnvelope BuildEnvelope(JsonElement root, string rawInput, HookExecutionOptions options, bool failed)
    {
        var rawEvent = CodecJson.ResolveEventName(root, options, ProviderKind.Cursor);
        var ctx = BuildBaseContext(root, rawEvent, options.RawMode);
        var state = CursorCanonicalWriter.MapEvent(root, ctx);
        var canonicalJson = options.RawMode ? (failed ? "{}" : rawInput) : CursorCanonicalWriter.WriteCanonical(root, state, _json);

        return new HookEnvelope
        {
            Provider = ProviderKind.Cursor,
            Event = state.EventKind,
            RawEventName = rawEvent,
            CanonicalJson = canonicalJson,
            SessionId = CodecJson.ParseSafeId(state.SessionId),
            WorkingDirectory = state.Cwd,
            ToolName = state.ToolName,
            OriginalToolName = CodecJson.GetString(root, "tool_name"),
            Command = state.Command,
            RawOriginalToolInputJson = ExtractRawObjectToolInput(root),
            ErrorMessage = state.ErrorMessage,
            IsInterrupt = state.IsInterrupt,
            Prompt = CodecJson.GetString(root, "prompt"),
            LastAssistantMessage = state.LastAssistantMessage,
            StopHookActive = state.StopHookActive,
            TranscriptPath = state.CanonicalTranscriptPath,
            RewriteAllowed = rawEvent == "preToolUse",
            InputFailOpenLogged = failed,
        };
    }

    /// <inheritdoc />
    public EncodedHookOutput Encode(HookEnvelope envelope, HookDecision decision, string? hookLabel)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(decision);

        if (decision.IsFailOpen)
        {
            return new EncodedHookOutput(0, CursorOutputEncoder.DefaultOutput(envelope.RawEventName), decision.StderrText ?? string.Empty);
        }

        var outputJson = CursorOutputEncoder.Encode(envelope, decision, hookLabel ?? "aw-hook", _json);
        var stderr = decision.ExitedTwo ? string.Empty : decision.StderrText ?? string.Empty;
        return new EncodedHookOutput(0, outputJson, stderr);
    }

    /// <inheritdoc />
    public EncodedHookOutput EncodeFailOpen(HookEventKind? eventKind, string? rawEventName)
    {
        var ev = CodecJson.ResolveFailOpenEventName(ProviderKind.Cursor, eventKind, rawEventName);
        return new EncodedHookOutput(0, CursorOutputEncoder.DefaultOutput(ev), string.Empty);
    }

    private CursorBaseContext BuildBaseContext(JsonElement root, string rawEvent, bool rawMode)
    {
        var sid = CodecJson.GetString(root, "conversation_id") ?? CodecJson.GetString(root, "session_id");
        var promptId = CodecJson.GetString(root, "generation_id");
        var transcript = CodecJson.NullIfEmpty(CodecJson.GetString(root, "transcript_path"))
            ?? CodecJson.NullIfEmpty(_env.GetVariable("CURSOR_TRANSCRIPT_PATH"));
        var cwd = CodecJson.NullIfEmpty(CodecJson.GetString(root, "cwd"))
            ?? CodecJson.FirstStringInArray(root, "workspace_roots")
            ?? CodecJson.NullIfEmpty(_env.GetVariable("CURSOR_PROJECT_DIR"));
        var lastText = !rawMode && rawEvent == "stop"
            ? CodecJson.NullIfEmpty(_files.ReadLastCursorAssistantText(transcript))
            : null;
        return new CursorBaseContext(rawEvent, sid, promptId, cwd, transcript, lastText);
    }

    private static string? ExtractRawObjectToolInput(JsonElement root) =>
        root.TryGetProperty("tool_input", out var ti) && ti.ValueKind == JsonValueKind.Object ? ti.GetRawText() : null;
}
